using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Products;

/// <summary>
/// Raw product data as received (from a form or file row) prior to validation. Numeric fields are
/// nullable so missing values can be distinguished from <c>0</c>.
/// </summary>
public sealed record ProductInput(
    string? Sku, string? Name, string? Description, string? Category, string? Presentation,
    string? UnitOfMeasure, decimal? Price, int? Stock, int? StockMin, string? ImageUrl);

/// <summary>
/// Validation outcome: either the normalized product or per-field validation errors (never both).
/// </summary>
public sealed record ProductValidation(ValidatedProduct? Product, Dictionary<string, string[]> Errors);

/// <summary>
/// RF-004 business validation rules for a product. Collects all field errors at once (using
/// camelCase keys matching the JSON contract) and produces a normalized product. Shared between
/// single-product creation and row-by-row bulk imports.
/// </summary>
public static class ProductRules
{
    public const int MaxSkuLength = 80;
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 2000;
    public const int MaxPresentationLength = 100;

    /// <summary>
    /// Fits comfortably in <c>numeric(12,2)</c> and prevents extreme typo amounts
    /// </summary>
    public const decimal MaxPrice = 99_999_999m;

    public static ProductValidation Validate(ProductInput input)
    {
        var errors = new Dictionary<string, string[]>();

        // SKU: unique alphanumeric identifier. Restricted to ASCII characters so
        // case-insensitive comparison in the database remains unambiguous.
        var sku = input.Sku?.Trim() ?? "";
        if (sku.Length == 0)
            errors["sku"] = ["El SKU es obligatorio"];
        else if (sku.Length > MaxSkuLength)
            errors["sku"] = [$"El SKU no puede superar los {MaxSkuLength} caracteres"];
        else if (!sku.All(IsValidSkuCharacter))
            errors["sku"] = ["El SKU solo admite letras sin tilde, números, guion, guion bajo y punto"];

        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0)
            errors["name"] = ["El nombre es obligatorio"];
        else if (name.Length > MaxNameLength)
            errors["name"] = [$"El nombre no puede superar los {MaxNameLength} caracteres"];

        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (description is { Length: > MaxDescriptionLength })
            errors["description"] = [$"La descripción no puede superar los {MaxDescriptionLength} caracteres"];

        var category = ProductOptions.ResolveCategory(input.Category);
        if (category is null)
            errors["category"] = [string.IsNullOrWhiteSpace(input.Category)
                ? "La categoría es obligatoria"
                : $"La categoría no es válida. Opciones: {string.Join(", ", ProductOptions.Categories)}"];

        var unit = ProductOptions.ResolveUnit(input.UnitOfMeasure);
        if (unit is null)
            errors["unitOfMeasure"] = [string.IsNullOrWhiteSpace(input.UnitOfMeasure)
                ? "La unidad de medida es obligatoria"
                : $"La unidad de medida no es válida. Opciones: {string.Join(", ", ProductOptions.Units)}"];

        // Presentation is optional: fall back to the unit of measure so it is never left blank.
        var presentation = string.IsNullOrWhiteSpace(input.Presentation) ? unit : input.Presentation.Trim();
        if (presentation is { Length: > MaxPresentationLength })
            errors["presentation"] = [$"La presentación no puede superar los {MaxPresentationLength} caracteres"];

        // Price: strictly greater than 0 (RF-004). Whole CLP pesos are required because CLP has no
        // decimals and Webpay only accepts integer amounts.
        if (input.Price is null)
            errors["price"] = ["El precio es obligatorio"];
        else if (input.Price <= 0)
            errors["price"] = ["El precio debe ser mayor a 0"];
        else if (input.Price != decimal.Truncate(input.Price.Value))
            errors["price"] = ["El precio debe ser en pesos chilenos enteros, sin decimales"];
        else if (input.Price > MaxPrice)
            errors["price"] = ["El precio no puede superar $99.999.999"];

        // Initial and minimum stock: integers greater than or equal to 0 (RF-004).
        if (input.Stock is null)
            errors["stock"] = ["El stock inicial es obligatorio"];
        else if (input.Stock < 0)
            errors["stock"] = ["El stock inicial debe ser un entero mayor o igual a 0"];

        if (input.StockMin is null)
            errors["stockMin"] = ["El stock mínimo es obligatorio"];
        else if (input.StockMin < 0)
            errors["stockMin"] = ["El stock mínimo debe ser un entero mayor o igual a 0"];

        var imageUrl = string.IsNullOrWhiteSpace(input.ImageUrl) ? null : input.ImageUrl.Trim();
        if (imageUrl is not null && !ProductImages.TryGetFileName(imageUrl, out _))
            errors["imageUrl"] = ["La imagen debe ser una de las ya subidas: usa la URL que devuelve la subida de imágenes"];

        if (errors.Count > 0)
            return new ProductValidation(null, errors);

        return new ProductValidation(
            new ValidatedProduct(
                sku.ToUpperInvariant(), name, description, category!, presentation!, unit!,
                input.Price!.Value, input.Stock!.Value, input.StockMin!.Value, imageUrl),
            errors);
    }

    private static bool IsValidSkuCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.';

}
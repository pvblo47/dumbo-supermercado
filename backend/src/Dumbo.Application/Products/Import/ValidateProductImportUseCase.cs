using System.Globalization;
using Dumbo.Application.Abstractions;
using static Dumbo.Application.Products.Import.ProductImportTemplate;

namespace Dumbo.Application.Products.Import;

/// <summary>
/// High-level result status of validating a bulk-import file before persistence.
/// </summary>
public enum ImportValidationOutcome { Valid, HasErrors, InvalidFile }

/// <summary>
/// Represents a single validation error on a spreadsheet row: 1-based row number, optional
/// column header name (<c>null</c> when row-wide), and human-readable reason.
/// </summary>
public sealed record ImportRowError(int Row, string? Column, string Reason)
{
    /// <summary>Formatted message matching the SRS display format (e.g., "Fila 14: Precio no numérico").</summary>
    public string Message => $"Fila {Row}: {Reason}";
}

/// <summary>
/// Full validation report for a bulk-import file. Contains validated <see cref="Products"/> when
/// valid, or capped row <see cref="Errors"/> plus <see cref="TotalErrors"/> when invalid.
/// </summary>
public sealed record ProductImportReport(
    ImportValidationOutcome Outcome, int TotalRows, IReadOnlyList<ValidatedProduct> Products,
    IReadOnlyList<ImportRowError> Errors, int TotalErrors, string? FileError = null)
{
    public static ProductImportReport InvalidFile(string error) =>
        new(ImportValidationOutcome.InvalidFile, 0, [], [], 0, error);
}

/// <summary>
/// Validates an entire RF-004 bulk-import file without persisting changes: checks file structure,
/// applies <see cref="ProductRules"/> per row, detects duplicate or existing SKUs, and verifies
/// that referenced product images have already been uploaded. Aggregates all errors so users
/// can fix everything in a single pass.
/// </summary>
public sealed class ValidateProductImportUseCase(
    IProductImportFileReader reader, IProductSkuLookup skuLookup, IProductImageStore images)
{
    private const string ExtraCellsMessage =
        "La fila tiene más columnas que la plantilla. Si un texto contiene coma o punto y coma, enciérralo entre comillas";

    // Maps camelCase validation/input field keys to template column indices for error reporting.
    private static readonly Dictionary<string, int> ColumnByField = new()
    {
        ["sku"] = Sku, ["name"] = Name, ["description"] = Description, ["category"] = Category,
        ["presentation"] = Presentation, ["unitOfMeasure"] = Unit, ["price"] = Price,
        ["stock"] = Stock, ["stockMin"] = StockMin, ["imageUrl"] = Image
    };

    public async Task<ProductImportReport> ExecuteAsync(
        Stream content, ImportFileFormat format, CancellationToken cancellationToken)
    {
        var read = await reader.ReadAsync(content, format, cancellationToken);
        if (read.Rows is null)
            return ProductImportReport.InvalidFile(read.FileError ?? "No se pudo leer el archivo");
        if (read.Rows.Count == 0)
            return ProductImportReport.InvalidFile("El archivo no tiene productos: solo contiene el encabezado");

        var errors = new List<(int Row, int Column, string Reason)>();
        var products = new List<ValidatedProduct>();

        // 1. Validate each row against the same business rules used for single-product creation.
        foreach (var row in read.Rows)
        {
            var (input, readErrors) = BuildInput(row);
            var validation = ProductRules.Validate(input);

            foreach (var (field, reason) in readErrors)
                errors.Add((row.RowNumber, ColumnByField[field], reason));

            // Suppress generic missing/invalid rules when parsing already reported a more specific error.
            foreach (var (field, messages) in validation.Errors.Where(error => !readErrors.ContainsKey(error.Key)))
                foreach (var message in messages)
                    errors.Add((row.RowNumber, ColumnByField[field], message));

            if (row.HasExtraCells)
                errors.Add((row.RowNumber, -1, ExtraCellsMessage));

            if (validation.Product is not null)
                products.Add(validation.Product);
        }

        // 2. Check for duplicate SKUs within the uploaded file (case-insensitive).
        var firstRowBySku = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in read.Rows)
        {
            var sku = row.Cells[Sku].ToUpperInvariant();
            if (sku.Length == 0)
                continue;

            if (firstRowBySku.TryGetValue(sku, out var firstRow))
                errors.Add((row.RowNumber, Sku, $"El SKU está repetido en el archivo (ya aparece en la fila {firstRow})"));
            else
                firstRowBySku[sku] = row.RowNumber;
        }

        // 3. Check against SKUs already stored in the catalog using the standard conflict message.
        var existing = await skuLookup.FindExistingAsync(firstRowBySku.Keys.ToList(), cancellationToken);
        foreach (var row in read.Rows)
        {
            var sku = row.Cells[Sku].ToUpperInvariant();
            if (sku.Length > 0 && existing.Contains(sku))
                errors.Add((row.RowNumber, Sku, CreateProductUseCase.SkuTakenMessage));
        }

        // 4. Verify that each referenced image exists in storage, querying once per normalized name.
        var imageExists = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var row in read.Rows)
        {
            var name = ProductImages.NormalizeFileName(row.Cells[Image]);
            if (name is null)
                continue;

            if (!imageExists.TryGetValue(name, out var exists))
            {
                exists = await images.ExistsAsync(name, cancellationToken);
                imageExists[name] = exists;
            }

            if (!exists)
                errors.Add((row.RowNumber, Image,
                    $"La imagen '{name}' no está subida. Súbela primero y escribe su nombre en esta columna"));
        }

        if (errors.Count == 0)
            return new ProductImportReport(ImportValidationOutcome.Valid, read.Rows.Count, products, [], 0);

        var ordered = errors
            .OrderBy(error => error.Row).ThenBy(error => error.Column)
            .Select(error => new ImportRowError(
                error.Row, error.Column < 0 ? null : Headers[error.Column], error.Reason))
            .ToList();

        return new ProductImportReport(
            ImportValidationOutcome.HasErrors, read.Rows.Count, [],
            ordered.Take(MaxReportedErrors).ToList(), ordered.Count);
    }

    // Converts raw row cell strings into typed ProductInput values and records parse-level errors
    // so ProductRules can validate semantic and domain constraints afterward.
    private static (ProductInput Input, Dictionary<string, string> Errors) BuildInput(ImportRow row)
    {
        var cells = row.Cells;
        var errors = new Dictionary<string, string>();

        // Parse with InvariantCulture without thousands separators so values like "1.890" are not
        // misread as 1890 and instead trigger the whole-peso validation rule.
        decimal? price = null;
        if (cells[Price].Length > 0)
        {
            if (decimal.TryParse(cells[Price], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var value))
                price = value;
            else
                errors["price"] = "Precio no numérico";
        }

        var stock = ParseInteger(cells[Stock], "Stock inicial", "stock", errors);
        var stockMin = ParseInteger(cells[StockMin], "Stock mínimo", "stockMin", errors);

        string? imageUrl = null;
        if (cells[Image].Length > 0)
        {
            var imageName = ProductImages.NormalizeFileName(cells[Image]);
            if (imageName is null)
                errors["imageUrl"] = "El nombre de la imagen no es válido: debe ser el de un archivo .jpg o .png ya subido";
            else
                imageUrl = ProductImages.ToUrl(imageName);
        }

        var input = new ProductInput(
            cells[Sku], cells[Name], cells[Description], cells[Category], cells[Presentation],
            cells[Unit], price, stock, stockMin, imageUrl);

        return (input, errors);
    }

    // Parses an integer cell using InvariantCulture, distinguishing non-numeric text from decimals.
    private static int? ParseInteger(string text, string label, string field, Dictionary<string, string> errors)
    {
        if (text.Length == 0)
            return null;

        if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            return value;

        // If it parses as a decimal rather than an integer, report a whole-number error instead.
        errors[field] = decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out _)
            ? $"{label} debe ser un número entero"
            : $"{label} no numérico";
        return null;
    }
}
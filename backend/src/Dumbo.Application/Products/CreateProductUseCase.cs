using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Products;

/// <summary>Possible outcomes of creating a product manually (RF-004).</summary>
public enum CreateProductOutcome { Created, Invalid, SkuTaken }

/// <summary>
/// Result returned by <see cref="CreateProductUseCase"/>, containing the created product on success
/// or field-level validation/uniqueness errors on failure.
/// </summary>
public sealed record CreateProductResult(
    CreateProductOutcome Outcome, ProductDetail? Product = null, Dictionary<string, string[]>? Errors = null);

/// <summary>
/// Manual product creation use case: validates business rules, verifies that any
/// referenced image already exists in storage, and persists the product. SKU uniqueness is enforced
/// by the store, which also handles race conditions between concurrent creations with the same SKU.
/// </summary>
public sealed class CreateProductUseCase(IProductAdminStore store, IProductImageStore images)
{
    /// <summary>
    /// Exact error message required by the SRS when the SKU already exists
    /// </summary>
    public const string SkuTakenMessage = "El SKU ya se encuentra registrado";

    /// <summary>
    /// Error message returned when a referenced product image has not been uploaded yet
    /// </summary>
    public const string ImageNotUploadedMessage =
        "La imagen no está subida. Súbela primero y usa la URL que devuelve la subida de imágenes";

    public async Task<CreateProductResult> ExecuteAsync(ProductInput input, CancellationToken cancellationToken)
    {
        var validation = ProductRules.Validate(input);
        if (validation.Product is null)
            return new CreateProductResult(CreateProductOutcome.Invalid, Errors: validation.Errors);

        // The URL format is already valid; confirm the backing file actually exists in image storage.
        if (ProductImages.TryGetFileName(validation.Product.ImageUrl, out var imageFile) &&
            !await images.ExistsAsync(imageFile, cancellationToken))
            return new CreateProductResult(
                CreateProductOutcome.Invalid,
                Errors: new Dictionary<string, string[]> { ["imageUrl"] = [ImageNotUploadedMessage] });

        var created = await store.AddAsync(validation.Product, cancellationToken);
        return created is null
            ? new CreateProductResult(
                CreateProductOutcome.SkuTaken, Errors: new Dictionary<string, string[]> { ["sku"] = [SkuTakenMessage] })
            : new CreateProductResult(CreateProductOutcome.Created, created);
    }
}
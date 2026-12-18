namespace Dumbo.Application.Abstractions;

/// <summary>
/// Product data that has already been validated and normalized (uppercase SKU, canonical category
/// and unit of measure), ready for persistence. Produced by <c>ProductRules</c>; the store does
/// not re-evaluate business validation rules.
/// </summary>
public sealed record ValidatedProduct(
    string Sku, string Name, string? Description, string Category, string Presentation,
    string UnitOfMeasure, decimal Price, int Stock, int StockMin, string? ImageUrl);

/// <summary>
/// Management view of a product. Includes internal fields (such as minimum stock) that the public
/// <see cref="ProductSummary"/> catalog model does not expose.
/// </summary>
public sealed record ProductDetail(
    int Id, string Sku, string Name, string? Description, string Category, string Presentation,
    string UnitOfMeasure, decimal Price, int Stock, int StockMin, string? ImageUrl);

/// <summary>Product write operations for Worker and Administrator roles (RF-004).</summary>
public interface IProductAdminStore
{
    /// <summary>
    /// Inserts the product. Returns <c>null</c> if the SKU already exists, either when detected
    /// prior to insert or when a concurrent request creates it first (unique index violation).
    /// </summary>
    Task<ProductDetail?> AddAsync(ValidatedProduct product, CancellationToken cancellationToken);

    /// <summary>
    /// Returns products whose current stock is at or below their configured minimum.
    /// </summary>
    Task<IReadOnlyList<ProductDetail>> GetStockAlertsAsync(
        CancellationToken cancellationToken);
}
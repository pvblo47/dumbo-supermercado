namespace Dumbo.Application.Abstractions;

/// <summary>
/// Persists multiple products in a single atomic operation for bulk import
/// </summary>
public interface IProductBatchStore
{
    /// <summary>
    /// Saves all products or none at all. Returns <c>false</c> without persisting anything if any SKU
    /// collides with an existing one (for instance, created concurrently after file validation).
    /// </summary>
    Task<bool> AddRangeAsync(IReadOnlyList<ValidatedProduct> products, CancellationToken cancellationToken);
}
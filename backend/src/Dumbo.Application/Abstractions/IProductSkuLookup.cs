namespace Dumbo.Application.Abstractions;

/// <summary>
/// Lookup abstraction for checking existing product SKUs during bulk-import validation.
/// </summary>
public interface IProductSkuLookup
{
    /// <summary>
    /// Returns, in uppercase, which of the requested <paramref name="skus"/> already exist in the
    /// catalog using case-insensitive matching.
    /// </summary>
    Task<IReadOnlySet<string>> FindExistingAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken);
}
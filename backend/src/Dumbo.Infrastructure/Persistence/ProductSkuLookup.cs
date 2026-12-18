using Dumbo.Application.Abstractions;
using Dumbo.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dumbo.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core implementation of <see cref="IProductSkuLookup"/> for checking
/// existing catalog SKUs during bulk-import validation.
/// </summary>
internal sealed class ProductSkuLookup(DumboDbContext db) : IProductSkuLookup
{
    /// <summary>
    /// Queries existing <see cref="Product"/> records using case-insensitive SKU matching and returns
    /// the matched SKUs normalized to uppercase.
    /// </summary>
    public async Task<IReadOnlySet<string>> FindExistingAsync(
        IReadOnlyCollection<string> skus, CancellationToken cancellationToken)
    {
        if (skus.Count == 0)
            return new HashSet<string>();

        // Deduplicate normalized SKUs upfront so the translated SQL IN clause stays compact.
        var upper = skus.Select(sku => sku.ToUpperInvariant()).Distinct().ToList();
        var found = await db.Set<Product>().AsNoTracking()
            .Where(product => upper.Contains(product.Sku.ToUpper()))
            .Select(product => product.Sku.ToUpper())
            .ToListAsync(cancellationToken);

        return found.ToHashSet(StringComparer.Ordinal);
    }
}
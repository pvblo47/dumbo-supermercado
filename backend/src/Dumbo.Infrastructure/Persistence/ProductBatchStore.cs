using Dumbo.Application.Abstractions;
using Dumbo.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dumbo.Infrastructure.Persistence;

internal sealed class ProductBatchStore(DumboDbContext db) : IProductBatchStore
{
    public async Task<bool> AddRangeAsync(IReadOnlyList<ValidatedProduct> products, CancellationToken cancellationToken)
    {
        db.Set<Product>().AddRange(products.Select(product => new Product
        {
            Sku = product.Sku,
            Name = product.Name,
            Description = product.Description,
            Category = product.Category,
            Presentation = product.Presentation,
            UnitOfMeasure = product.UnitOfMeasure,
            Price = product.Price,
            Stock = product.Stock,
            StockMin = product.StockMin,
            ImageUrl = product.ImageUrl
        }));

        try
        {
            // A single SaveChanges means a single transaction: if anything fails, no row is persisted.
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            return false;
        }
    }
}
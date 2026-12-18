using Dumbo.Application.Abstractions;
using Dumbo.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dumbo.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL product write operations for Worker and Administrator roles
/// </summary>
internal sealed class ProductAdminStore(DumboDbContext db) : IProductAdminStore
{
    public async Task<ProductDetail?> AddAsync(ValidatedProduct product, CancellationToken cancellationToken)
    {
        // Case-insensitive check: incoming SKUs are already uppercased, but legacy rows may have
        // lowercase SKUs. Reject matches as duplicate SKUs.
        var exists = await db.Set<Product>().AnyAsync(existing => existing.Sku.ToUpper() == product.Sku, cancellationToken);
        if (exists)
            return null;

        var entity = new Product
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
        };
        db.Add(entity);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        // Concurrent creations with the same SKU can both pass the check above; the database
        // unique index (IX_products_sku) ensures only one succeeds, and the loser is reported as duplicate.
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            db.Entry(entity).State = EntityState.Detached;
            return null;
        }

        return new ProductDetail(
            entity.Id, entity.Sku, entity.Name, entity.Description, entity.Category, entity.Presentation,
            entity.UnitOfMeasure, entity.Price, entity.Stock, entity.StockMin, entity.ImageUrl);
    }

       public async Task<IReadOnlyList<ProductDetail>> GetStockAlertsAsync(
        CancellationToken cancellationToken)
    {
        return await db.Set<Product>()
            .AsNoTracking()
            .Where(product => product.Stock <= product.StockMin)
            .OrderBy(product => product.Stock)
            .ThenBy(product => product.Name)
            .Select(product => new ProductDetail(
                product.Id,
                product.Sku,
                product.Name,
                product.Description,
                product.Category,
                product.Presentation,
                product.UnitOfMeasure,
                product.Price,
                product.Stock,
                product.StockMin,
                product.ImageUrl))
            .ToListAsync(cancellationToken);
    }

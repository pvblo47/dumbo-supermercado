using Dumbo.Application.Abstractions;
using Dumbo.Application.Carts;
using Dumbo.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dumbo.Infrastructure.Persistence;

internal sealed class CartStore(DumboDbContext db) : ICartStore
{
    public async Task<CartSummary> GetAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var lines = await db.CartItems.AsNoTracking()
            .Where(item => item.ClientId == clientId)
            .OrderBy(item => item.ProductId)
            .Select(item => new CartLine(item.ProductId, item.Product.Sku, item.Product.Name,
                item.Product.Presentation, item.Product.ImageUrl, item.Product.Price, item.Product.Stock, item.Quantity))
            .ToListAsync(cancellationToken);

        return new CartSummary(lines);
    }

    public async Task<AddCartItemResult> AddAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Serialize this customer's cart writes and keep the same lock order as account deletion.
        var clients = await db.Database.SqlQuery<Guid>($"""
            SELECT id FROM users
            WHERE id = {clientId} AND role = {(int)UserRole.Client} AND status = {(int)UserStatus.Active}
              AND session_version = {sessionVersion}
            FOR NO KEY UPDATE
            """).ToListAsync(cancellationToken);

        if (clients.Count == 0)
            return new AddCartItemResult(AddCartItemOutcome.SessionChanged);

        // Check catalog stock and persist in the same statement. The customer lock prevents other
        // writes to their cart during this operation. The stock check does not reserve inventory.
        var writes = await db.Database.SqlQuery<CartWriteResult>($"""
            WITH catalog_product AS (
                SELECT stock FROM products WHERE id = {productId}
            ), saved AS (
                INSERT INTO cart_items (client_id, product_id, quantity)
                SELECT {clientId}, {productId}, {quantity}
                FROM catalog_product
                LEFT JOIN cart_items AS existing ON existing.client_id = {clientId}
                    AND existing.product_id = {productId}
                WHERE COALESCE(existing.quantity, 0)::bigint + {quantity} <= catalog_product.stock
                ON CONFLICT (client_id, product_id) DO UPDATE
                SET quantity = cart_items.quantity + EXCLUDED.quantity
                RETURNING 1
            )
            SELECT (SELECT stock FROM catalog_product) AS "AvailableStock",
                EXISTS (SELECT 1 FROM saved) AS "Saved"
            """).ToListAsync(cancellationToken);
        var write = writes[0];
        if (write.AvailableStock is null)
            return new AddCartItemResult(AddCartItemOutcome.ProductNotFound);
        if (!write.Saved)
            return new AddCartItemResult(AddCartItemOutcome.InsufficientStock, AvailableStock: write.AvailableStock);

        var cart = await GetAsync(clientId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AddCartItemResult(AddCartItemOutcome.Added, cart);
    }

    private sealed record CartWriteResult(int? AvailableStock, bool Saved);
}

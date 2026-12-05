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
        if (!await LockActiveClientAsync(clientId, sessionVersion, cancellationToken))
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

    /// <summary>
    /// Replaces the quantity of an existing line item. Uses the same pattern as <see cref="AddAsync"/>:
    /// locks the customer row and validates available stock inside the same write statement. If any
    /// check fails, no update is committed and the cart remains unchanged.
    /// </summary>
    public async Task<SetCartItemQuantityResult> SetQuantityAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (!await LockActiveClientAsync(clientId, sessionVersion, cancellationToken))
            return new SetCartItemQuantityResult(SetCartItemQuantityOutcome.SessionChanged);

        // Always scope by (token client_id, product_id) so a customer cannot access another user's
        // line item. Evaluate stock in the same UPDATE while reading `line` first to distinguish
        // a missing line from insufficient stock.
        var updates = await db.Database.SqlQuery<CartUpdateResult>($"""
            WITH line AS (
                SELECT 1 FROM cart_items WHERE client_id = {clientId} AND product_id = {productId}
            ), catalog_product AS (
                SELECT stock FROM products WHERE id = {productId}
            ), saved AS (
                UPDATE cart_items SET quantity = {quantity}
                WHERE client_id = {clientId} AND product_id = {productId}
                    AND {quantity} <= (SELECT stock FROM catalog_product)
                RETURNING 1
            )
            SELECT EXISTS (SELECT 1 FROM line) AS "LineExists",
                (SELECT stock FROM catalog_product) AS "AvailableStock",
                EXISTS (SELECT 1 FROM saved) AS "Saved"
            """).ToListAsync(cancellationToken);
        var update = updates[0];

        if (!update.LineExists)
            return new SetCartItemQuantityResult(SetCartItemQuantityOutcome.ItemNotFound);
        if (!update.Saved)
            return new SetCartItemQuantityResult(
                SetCartItemQuantityOutcome.InsufficientStock, AvailableStock: update.AvailableStock);

        var cart = await GetAsync(clientId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SetCartItemQuantityResult(SetCartItemQuantityOutcome.Updated, cart);
    }

    /// <summary>
    /// Removes the customer's line item. Idempotent: deleting a missing line does not fail, allowing
    /// repeated "Remove" actions (double clicks or retries after a timeout) safely.
    /// </summary>
    public async Task<RemoveCartItemResult> RemoveAsync(
        Guid clientId, Guid sessionVersion, int productId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (!await LockActiveClientAsync(clientId, sessionVersion, cancellationToken))
            return new RemoveCartItemResult(RemoveCartItemOutcome.SessionChanged);

        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM cart_items WHERE client_id = {clientId} AND product_id = {productId}
            """, cancellationToken);

        var cart = await GetAsync(clientId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RemoveCartItemResult(RemoveCartItemOutcome.Removed, cart);
    }

    /// <summary>
    /// Serializes cart writes for this customer and verifies that the account remains active with
    /// the matching session version, preserving the same lock order used by account deletion.
    /// </summary>
    private async Task<bool> LockActiveClientAsync(Guid clientId, Guid sessionVersion, CancellationToken cancellationToken)
    {
        var clients = await db.Database.SqlQuery<Guid>($"""
            SELECT id FROM users
            WHERE id = {clientId} AND role = {(int)UserRole.Client} AND status = {(int)UserStatus.Active}
              AND session_version = {sessionVersion}
            FOR NO KEY UPDATE
            """).ToListAsync(cancellationToken);

        return clients.Count > 0;
    }

    private sealed record CartWriteResult(int? AvailableStock, bool Saved);

    private sealed record CartUpdateResult(bool LineExists, int? AvailableStock, bool Saved);
}
using Dumbo.Application.Abstractions;
using Dumbo.Application.Carts;
using Dumbo.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dumbo.Infrastructure.Persistence;

internal sealed class CheckoutReservationStore(DumboDbContext db, ICartStore carts, TimeProvider clock)
    : ICheckoutReservationStore
{
    public async Task<ReserveCheckoutResult> ReserveAsync(Guid clientId, Guid sessionVersion, decimal confirmedTotal,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (!await CartStore.LockActiveClientAsync(db, clientId, sessionVersion, cancellationToken))
            return new(ReserveCheckoutOutcome.SessionChanged);

        var now = clock.GetUtcNow().UtcDateTime;
        var existing = await db.Holding(now).AsNoTracking()
            .Where(order => order.ClientId == clientId)
            .Select(order => new CheckoutReservation(order.Id, order.Total, order.ReservedUntil))
            .SingleOrDefaultAsync(cancellationToken);

        if (existing is not null)
            return existing.Total == confirmedTotal
                ? new(ReserveCheckoutOutcome.Reserved, existing)
                : new(ReserveCheckoutOutcome.ReservationActive);

        // Lock catalog rows in ID order so buyers contending for multiple products use the same lock order.
        var products = await db.Database.SqlQuery<int>($"""
            SELECT product.id FROM products AS product
            INNER JOIN cart_items AS item ON item.product_id = product.id
            WHERE item.client_id = {clientId}
            ORDER BY product.id
            FOR NO KEY UPDATE OF product
            """).ToListAsync(cancellationToken);

        if (products.Count == 0)
            return new(ReserveCheckoutOutcome.EmptyCart);

        // This statement sees the reservations committed by any checkout that held those locks first.
        var cart = await carts.GetAsync(clientId, cancellationToken);
        if (cart.Total != confirmedTotal)
            return new(ReserveCheckoutOutcome.TotalChanged);
        if (cart.Items.Any(item => item.Quantity > item.AvailableStock))
            return new(ReserveCheckoutOutcome.InsufficientStock);

        now = clock.GetUtcNow().UtcDateTime;
        // Match PostgreSQL timestamp precision so the first response and a retry agree exactly.
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        var order = new PurchaseOrder
        {
            ClientId = clientId,
            CreatedAt = now,
            ReservedUntil = now.AddMinutes(15),
            Total = cart.Total,
            Lines = cart.Items.Select(item => new PurchaseOrderLine
            {
                ProductId = item.ProductId,
                Sku = item.Sku,
                Name = item.Name,
                UnitPrice = item.UnitPrice,
                Quantity = item.Quantity
            }).ToList()
        };

        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(ReserveCheckoutOutcome.Reserved, new CheckoutReservation(order.Id, order.Total, order.ReservedUntil));
    }
}

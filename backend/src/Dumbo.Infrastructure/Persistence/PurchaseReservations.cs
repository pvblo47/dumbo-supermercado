using Dumbo.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dumbo.Infrastructure.Persistence;

internal static class PurchaseReservations
{
    public static IQueryable<PurchaseOrder> Holding(this DumboDbContext db, DateTime now) =>
        db.PurchaseOrders.Where(order => order.ReservationReleasedAt == null &&
            (order.ReservedUntil > now || order.WebpayStartedAt != null));

    public static Task LockClientAsync(DumboDbContext db, Guid clientId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT id FROM users WHERE id = {clientId} FOR NO KEY UPDATE
            """).ToListAsync(cancellationToken);
}

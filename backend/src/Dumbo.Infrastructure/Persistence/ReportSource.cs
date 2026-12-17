using System.Data;
using Dumbo.Application.Reports;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Dumbo.Infrastructure.Persistence;

/// <summary>Reads the store data for a report cut without being able to modify it.</summary>
public sealed class ReportSource(DumboDbContext db)
{
    /// <param name="cutoffUtc">Sales paid at this moment or later are left for a following cut.</param>
    public async Task<ReportSnapshot> ReadAsync(DateTime cutoffUtc, CancellationToken cancellationToken)
    {
        // The whole history is read at once, so the 5 seconds allowed to store requests may not be enough.
        db.Database.SetCommandTimeout(TimeSpan.FromSeconds(60));
        // Every query sees the same moment, even if purchases complete meanwhile.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await db.Database.ExecuteSqlAsync($"SET TRANSACTION READ ONLY", cancellationToken);

        var paid = db.PurchaseOrders.AsNoTracking().Where(order => order.PaymentState == PurchasePaymentState.Paid);
        var dated = paid.Where(order => order.PaidAt < cutoffUtc);

        // shortcut: loads every sale in memory, read in batches if the history outgrows the API container.
        var orders = await dated.OrderBy(order => order.Id)
            .Select(order => new SourceOrder(order.Id, order.PaidAt!.Value, order.Total,
                (from line in order.Lines
                 join product in db.Set<Product>() on line.ProductId equals product.Id
                 orderby line.ProductId
                 select new SourceLine(line.ProductId, line.Name, product.Category, line.Quantity, line.UnitPrice)).ToList()))
            .ToListAsync(cancellationToken);

        var states = await db.PurchaseOrders.Where(order => order.PaymentState != PurchasePaymentState.Paid)
            .GroupBy(order => order.PaymentState)
            .Select(group => new { State = group.Key, Orders = group.Count() })
            .ToDictionaryAsync(group => group.State, group => group.Orders, cancellationToken);

        var stock = await db.Set<Product>()
            .GroupBy(product => new { product.Category, product.UnitOfMeasure })
            .Select(group => new CategoryStock(group.Key.Category, group.Key.UnitOfMeasure, group.Sum(product => (long)product.Stock)))
            .ToListAsync(cancellationToken);

        return new(orders, await TotalsAsync(dated), await TotalsAsync(paid.Where(order => order.PaidAt == null)), states, stock);

        async Task<OrderTotals> TotalsAsync(IQueryable<PurchaseOrder> query) =>
            new(await query.CountAsync(cancellationToken), await query.SumAsync(order => order.Total, cancellationToken));
    }
}

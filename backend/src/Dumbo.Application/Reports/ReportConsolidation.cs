using Dumbo.Domain.Enums;

namespace Dumbo.Application.Reports;

public sealed record SourceLine(int ProductId, string Name, string Category, int Quantity, decimal UnitPrice);

public sealed record SourceOrder(Guid Id, DateTime PaidAt, decimal Total, IReadOnlyList<SourceLine> Lines);

public sealed record OrderTotals(int Orders, decimal Amount);

public sealed record CategoryStock(string Category, string Unit, long Stock);

/// <summary>
/// One consistent view of the store. <see cref="Paid"/> is added up by the database, not from
/// <see cref="Orders"/>, so it can expose orders lost or repeated while reading.
/// </summary>
public sealed record ReportSnapshot(
    IReadOnlyList<SourceOrder> Orders,
    OrderTotals Paid,
    OrderTotals PaidWithoutDate,
    IReadOnlyDictionary<PurchasePaymentState, int> UnpaidOrdersByState,
    IReadOnlyList<CategoryStock> Stock);

public sealed record SaleLine(Guid OrderId, DateOnly Day, int ProductId, string Name, string Category, int Units, decimal Amount);

/// <summary>An excluded order counts once. The first reason is the main one.</summary>
public sealed record ExcludedOrder(Guid OrderId, DateOnly Day, decimal Amount, IReadOnlyList<string> Reasons);

public sealed record ConsolidatedSales(
    IReadOnlyList<SaleLine> Lines, IReadOnlyList<ExcludedOrder> Excluded, OrderTotals Reported, OrderTotals ExcludedTotals);

public static class ReportConsolidation
{
    public const string IncompleteData = "DATOS_INCOMPLETOS";
    public const string ZeroPrice = "PRECIO_CERO";
    public const string TotalMismatch = "TOTAL_DESCUADRADO";

    /// <exception cref="InvalidOperationException">The amounts or order counts do not reconcile, so nothing may be published.</exception>
    public static ConsolidatedSales Consolidate(ReportSnapshot snapshot)
    {
        var lines = new List<SaleLine>();
        var excluded = new List<ExcludedOrder>();
        foreach (var order in snapshot.Orders)
        {
            var day = ReportSchedule.LocalDay(order.PaidAt);
            var reasons = ReasonsToExclude(order).ToList();
            if (reasons.Count > 0)
                excluded.Add(new(order.Id, day, order.Total, reasons));
            else
                lines.AddRange(order.Lines.Select(line => new SaleLine(order.Id, day, line.ProductId, line.Name,
                    line.Category, line.Quantity, line.UnitPrice * line.Quantity)));
        }

        // Add up the lines to publish rather than the order totals: these are the amounts the reports will show.
        var reported = new OrderTotals(snapshot.Orders.Count - excluded.Count, lines.Sum(line => line.Amount));
        var excludedTotals = new OrderTotals(excluded.Count, excluded.Sum(order => order.Amount));
        if (snapshot.Paid.Amount != reported.Amount + excludedTotals.Amount ||
            snapshot.Paid.Orders != reported.Orders + excludedTotals.Orders)
            throw new InvalidOperationException(
                $"La conciliación no cuadra. Origen {snapshot.Paid}, reportado {reported}, excluido {excludedTotals}.");

        return new(lines, excluded, reported, excludedTotals);
    }

    // Quantities and product references need no check: the source database already enforces them.
    private static IEnumerable<string> ReasonsToExclude(SourceOrder order)
    {
        if (order.Lines.Any(line => string.IsNullOrWhiteSpace(line.Name) || string.IsNullOrWhiteSpace(line.Category)))
            yield return IncompleteData;
        if (order.Lines.Any(line => line.UnitPrice == 0))
            yield return ZeroPrice;
        if (order.Lines.Sum(line => line.UnitPrice * line.Quantity) != order.Total)
            yield return TotalMismatch;
    }
}

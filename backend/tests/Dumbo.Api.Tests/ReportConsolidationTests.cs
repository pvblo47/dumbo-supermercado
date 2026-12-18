using Dumbo.Application.Reports;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Scenario = Dumbo.Api.Tests.CartEndpointTests.Scenario;

namespace Dumbo.Api.Tests;

public sealed class ReportConsolidationTests
{
    private static readonly Dictionary<int, int> NoEquivalences = [];
    private static readonly DateTime Noon = Utc("2026-12-12T15:00");

    [Fact]
    public void Valid_orders_are_reported_and_each_faulty_order_is_excluded_once()
    {
        var first = Order(6000, Line(1, 2, 3000));
        var second = Order(4000, Line(1, 2, 500), Line(2, 1, 3000));
        // One bad line discards the order's other lines too, and several defects still count once.
        var faulty = Order(9000, Line(1, 1, 5000), Line(2, 1, 0) with { Category = " " });

        var result = ReportConsolidation.Consolidate(Snapshot(new(3, 19000), first, second, faulty), NoEquivalences);

        Assert.Equal(new OrderTotals(2, 10000), result.Reported);
        Assert.Equal(5, result.Lines.Sum(line => line.Units));
        Assert.DoesNotContain(result.Lines, line => line.OrderId == faulty.Id);
        var excluded = Assert.Single(result.Excluded);
        Assert.Equal((faulty.Id, 9000m), (excluded.OrderId, excluded.Amount));
        Assert.Equal([ReportConsolidation.IncompleteData, ReportConsolidation.ZeroPrice, ReportConsolidation.TotalMismatch],
            excluded.Reasons);
    }

    [Fact]
    public void Order_without_lines_is_excluded() =>
        Assert.Equal([ReportConsolidation.TotalMismatch],
            Assert.Single(ReportConsolidation.Consolidate(Snapshot(new(1, 1000), Order(1000)), NoEquivalences).Excluded).Reasons);

    [Theory]
    [InlineData(1, 1001)]
    [InlineData(2, 1000)]
    public void Difference_with_the_source_stops_the_cut(int orders, int amount) =>
        Assert.Throws<InvalidOperationException>(() =>
            ReportConsolidation.Consolidate(Snapshot(new(orders, amount), Order(1000, Line(1, 1, 1000))), NoEquivalences));

    [Fact]
    public void Verified_duplicates_count_as_one_product_in_sales_and_stock()
    {
        var order = Order(3000, Line(1, 1, 1000) with { Category = "Bebidas" }, Line(2, 1, 1000), Line(3, 1, 1000));
        var snapshot = Snapshot(new(1, 3000), order) with
        {
            Products = [new(1, "Bebida 1.5L", "Bebidas", "Unidad", 5), new(2, "bebida 1,5 lts", "Otros", "Unidad", 7),
                new(3, "Bebida litro y medio", "Otros", "Unidad", 1)]
        };

        // 3 reaches 1 through 2.
        var result = ReportConsolidation.Consolidate(snapshot, new Dictionary<int, int> { [2] = 1, [3] = 2 });

        Assert.All(result.Lines, line => Assert.Equal((1, "Bebidas"), (line.ProductId, line.Category)));
        Assert.Equal(new OrderTotals(1, 3000), result.Reported);
        Assert.Equal([new CategoryStock("Bebidas", "Unidad", 13)], result.Stock);
    }

    [Theory]
    [InlineData("2026-12-13T02:30", "2026-12-12")] // 23:30 in summer, UTC-3.
    [InlineData("2026-12-13T03:00", "2026-12-13")]
    [InlineData("2026-07-13T03:30", "2026-07-12")] // 23:30 in winter, UTC-4.
    public void Payment_belongs_to_its_chilean_day(string paidAt, string day) =>
        Assert.Equal(DateOnly.Parse(day), ReportSchedule.LocalDay(Utc(paidAt)));

    [Theory]
    [InlineData("2026-12-13T06:00", null, "2026-12-13T03:00")]
    [InlineData("2026-12-13T05:59", null, "2026-12-12T03:00")] // Before 03:00 only the previous cut can be missing.
    [InlineData("2026-12-13T05:59", "2026-12-12T03:00", null)]
    [InlineData("2026-12-13T21:00", "2026-12-10T03:00", "2026-12-13T03:00")] // The VM was off for days.
    [InlineData("2026-12-13T21:00", "2026-12-13T03:00", null)]
    [InlineData("2026-12-13T21:00", "2026-12-13T18:00", null)] // A manual cut already covers more.
    [InlineData("2026-09-06T12:00", null, "2026-09-06T04:00")] // Midnight does not exist on this day.
    public void Pending_cut_is_detected_once(string now, string? last, string? expected) =>
        Assert.Equal(expected is null ? null : Utc(expected),
            ReportSchedule.PendingCutoff(Utc(now), last is null ? null : Utc(last)));

    private static DateTime Utc(string value) => DateTime.SpecifyKind(DateTime.Parse(value), DateTimeKind.Utc);

    private static SourceLine Line(int product, int quantity, decimal price) => new(product, "Pan", "Panadería", quantity, price);

    private static SourceOrder Order(decimal total, params SourceLine[] lines) => new(Guid.NewGuid(), Noon, total, lines);

    private static ReportSnapshot Snapshot(OrderTotals paid, params SourceOrder[] orders) =>
        new(orders, paid, new(0, 0), new Dictionary<PurchasePaymentState, int>(), []);
}

[Collection("PostgreSQL migrations")]
public sealed class ReportSourceTests
{
    [PostgresFact]
    public async Task Snapshot_reads_dated_paid_orders_before_the_cutoff_and_reconciles()
    {
        await using var env = await Scenario.StartAsync();
        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var cutoff = new DateTime(2026, 12, 13, 3, 0, 0, DateTimeKind.Utc);
        var source = new ReportSource(db);
        // The test database is shared, so compare against what other tests left in it.
        var before = await source.ReadAsync(cutoff, CancellationToken.None);

        var sold = Order(PurchasePaymentState.Paid, cutoff.AddMinutes(-1));
        var mismatched = Order(PurchasePaymentState.Paid, cutoff.AddMinutes(-1), total: 1);
        var atCutoff = Order(PurchasePaymentState.Paid, cutoff);
        db.AddRange(sold, mismatched, atCutoff, Order(PurchasePaymentState.Paid, null),
            Order(PurchasePaymentState.CancellationRequested, null));
        await db.SaveChangesAsync();

        var after = await source.ReadAsync(cutoff, CancellationToken.None);
        var sales = ReportConsolidation.Consolidate(after, new Dictionary<int, int>());

        Assert.Equal(new OrderTotals(before.Paid.Orders + 2, before.Paid.Amount + 4981), after.Paid);
        Assert.Equal(new OrderTotals(before.PaidWithoutDate.Orders + 1, before.PaidWithoutDate.Amount + 4980), after.PaidWithoutDate);
        Assert.Equal(before.UnpaidOrdersByState.GetValueOrDefault(PurchasePaymentState.CancellationRequested) + 1,
            after.UnpaidOrdersByState[PurchasePaymentState.CancellationRequested]);
        Assert.Contains(after.Products, product => product.Id == env.Product.Id && product.Stock == env.Product.Stock);
        Assert.DoesNotContain(after.Orders, order => order.Id == atCutoff.Id);
        Assert.Contains(sales.Excluded, order => order.OrderId == mismatched.Id);
        // The order keeps its own name and price; only the category comes from the current product.
        Assert.Equal(new SaleLine(sold.Id, new(2026, 12, 12), env.Product.Id, "Pan de ayer", env.Product.Category, 2, 4980),
            Assert.Single(sales.Lines, line => line.OrderId == sold.Id));

        PurchaseOrder Order(PurchasePaymentState state, DateTime? paidAt, decimal total = 4980) => new()
        {
            ClientId = env.Customer.Id,
            CreatedAt = cutoff.AddHours(-1),
            ReservedUntil = cutoff,
            Total = total,
            PaymentState = state,
            PaidAt = paidAt,
            Lines = [new() { ProductId = env.Product.Id, Sku = env.Product.Sku, Name = "Pan de ayer", UnitPrice = 2490, Quantity = 2 }]
        };
    }
}

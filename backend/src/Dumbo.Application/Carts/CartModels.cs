namespace Dumbo.Application.Carts;

public sealed record CartLine(
    int ProductId, string Sku, string Name, string Presentation, string? ImageUrl,
    decimal UnitPrice, int AvailableStock, int Quantity)
{
    public decimal LineTotal => UnitPrice * Quantity;
}

public sealed record CartSummary(IReadOnlyList<CartLine> Items)
{
    public Guid? ActiveOrderId { get; init; }
    public long ItemCount => Items.Sum(line => (long)line.Quantity);
    public decimal Total => Items.Sum(line => line.LineTotal);
    public string Currency => "CLP";
}

public enum AddCartItemOutcome { Added, Invalid, ProductNotFound, InsufficientStock, SessionChanged, CartLocked }

public sealed record AddCartItemResult(
    AddCartItemOutcome Outcome,
    CartSummary? Cart = null,
    int? AvailableStock = null,
    Dictionary<string, string[]>? Errors = null);

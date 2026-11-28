namespace Dumbo.Domain.Entities;

public sealed class CartItem
{
    public Guid ClientId { get; init; }
    public int ProductId { get; init; }
    public Product Product { get; private set; } = null!;
    public int Quantity { get; init; }
}

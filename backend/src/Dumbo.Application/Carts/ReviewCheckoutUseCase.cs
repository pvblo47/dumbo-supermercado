using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Carts;

public sealed record CheckoutIssue(string Code, string Message);

public sealed record CheckoutReview(CartSummary Cart, CheckoutIssue? Issue)
{
    public bool CanProceed => Issue is null;
}

public sealed class ReviewCheckoutUseCase(ICartStore cartStore)
{
    public async Task<CheckoutReview> ExecuteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var cart = await cartStore.GetAsync(clientId, cancellationToken);

        if (cart.Items.Count == 0)
            return new CheckoutReview(cart, new CheckoutIssue("CART_EMPTY", "Tu carrito está vacío"));

        if (cart.Items.Any(line => line.Quantity > line.AvailableStock))
        {
            return new CheckoutReview(cart, new CheckoutIssue(
                "INSUFFICIENT_STOCK",
                "Uno o más productos en el carrito no cuentan con stock suficiente para completar la compra"));
        }

        return new CheckoutReview(cart, null);
    }
}

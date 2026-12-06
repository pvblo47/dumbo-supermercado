using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Carts;

/// <summary>
/// Updates the quantity of an existing line item in the customer's cart. Replaces the
/// current quantity rather than incrementing it (use <c>POST</c> to add incrementally). Performs
/// input validation only; item existence and stock availability are verified inside the same
/// store transaction that persists the change to prevent race conditions from exceeding stock.
/// </summary>
public sealed class SetCartItemQuantityUseCase(ICartStore store)
{
    public Task<SetCartItemQuantityResult> ExecuteAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (productId <= 0)
            errors["productId"] = ["El identificador del producto debe ser un entero mayor a 0"];

        // Zero does not remove the item; clients must use DELETE per the cart API contract.
        if (quantity <= 0)
            errors["quantity"] = ["La cantidad debe ser un entero mayor a 0"];

        if (errors.Count > 0)
            return Task.FromResult(
                new SetCartItemQuantityResult(SetCartItemQuantityOutcome.Invalid, Errors: errors));

        return store.SetQuantityAsync(clientId, sessionVersion, productId, quantity, cancellationToken);
    }
}
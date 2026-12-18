using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Carts;

/// <summary>
/// Removes a line item from the customer's cart Idempotent: removing
/// an item that is already absent returns the current cart without error.
/// </summary>
public sealed class RemoveCartItemUseCase(ICartStore store)
{
    public Task<RemoveCartItemResult> ExecuteAsync(
        Guid clientId, Guid sessionVersion, int productId, CancellationToken cancellationToken)
    {
        if (productId <= 0)
            return Task.FromResult(new RemoveCartItemResult(RemoveCartItemOutcome.Invalid,
                Errors: new Dictionary<string, string[]>
                {
                    ["productId"] = ["El identificador del producto debe ser un entero mayor a 0"]
                }));

        return store.RemoveAsync(clientId, sessionVersion, productId, cancellationToken);
    }
}
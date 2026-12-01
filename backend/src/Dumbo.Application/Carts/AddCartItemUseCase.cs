using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Carts;

public sealed class AddCartItemUseCase(ICartStore store)
{
    public Task<AddCartItemResult> ExecuteAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (productId <= 0)
            errors["productId"] = ["El identificador del producto debe ser un entero mayor a 0"];
        if (quantity <= 0)
            errors["quantity"] = ["La cantidad debe ser un entero mayor a 0"];
        if (errors.Count > 0)
            return Task.FromResult(new AddCartItemResult(AddCartItemOutcome.Invalid, Errors: errors));

        return store.AddAsync(clientId, sessionVersion, productId, quantity, cancellationToken);
    }
}

using Dumbo.Application.Carts;

namespace Dumbo.Application.Abstractions;

public interface ICartStore
{
    Task<CartSummary> GetAsync(Guid clientId, CancellationToken cancellationToken);

    Task<AddCartItemResult> AddAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken);
}

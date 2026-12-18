using Dumbo.Application.Carts;

namespace Dumbo.Application.Abstractions;

/// <summary>
/// Persistence abstraction for managing a customer's shopping cart, enforcing session validity
/// and atomic stock checks across mutations.
/// </summary>
public interface ICartStore
{
    /// <summary>Retrieves the current cart summary and line items for the given customer.</summary>
    Task<CartSummary> GetAsync(Guid clientId, CancellationToken cancellationToken);

    /// <summary>Adds a product to the customer's cart or increments its existing quantity after validating stock.</summary>
    Task<AddCartItemResult> AddAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the quantity of an existing line item for the customer, atomically validating current available stock.
    /// </summary>
    Task<SetCartItemQuantityResult> SetQuantityAsync(
        Guid clientId, Guid sessionVersion, int productId, int quantity, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the customer's line item. If it did not exist, still returns the current cart
    /// </summary>
    Task<RemoveCartItemResult> RemoveAsync(
        Guid clientId, Guid sessionVersion, int productId, CancellationToken cancellationToken);
}
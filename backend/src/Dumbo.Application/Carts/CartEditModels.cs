namespace Dumbo.Application.Carts;

/// <summary>
/// Outcome of updating the quantity of an existing cart line item
/// </summary>
public enum SetCartItemQuantityOutcome
{
    Updated,

    /// <summary>
    /// The requested quantity or product identifier is not a positive integer greater than zero
    /// </summary>
    Invalid,

    /// <summary>
    /// The item does not exist in the authenticated customer's cart (including when it belongs to another user)
    /// </summary>
    ItemNotFound,

    /// <summary>
    /// The requested quantity exceeds current available stock; the cart remains unchanged.
    /// </summary>
    InsufficientStock,

    /// <summary>
    /// The user account is no longer active or its session version changed
    /// </summary>
    SessionChanged,
    CartLocked
}

/// <summary>
/// Result returned by <see cref="SetCartItemQuantityUseCase"/>, carrying the updated cart snapshot,
/// available stock on conflict, or field-level validation errors.
/// </summary>
public sealed record SetCartItemQuantityResult(
    SetCartItemQuantityOutcome Outcome,
    CartSummary? Cart = null,
    int? AvailableStock = null,
    Dictionary<string, string[]>? Errors = null);

/// <summary>
/// Outcome of removing a line item from the customer's cart (<c>DELETE /api/cart/items/{productId}</c>).
/// </summary>
public enum RemoveCartItemOutcome
{
    /// <summary>
    /// The line item is no longer in the cart, including when it was already absent
    /// </summary>
    Removed,

    Invalid,
    SessionChanged,
    CartLocked
}

/// <summary>
/// Result returned by <see cref="RemoveCartItemUseCase"/>, including the refreshed cart summary or validation errors.
/// </summary>
public sealed record RemoveCartItemResult(
    RemoveCartItemOutcome Outcome,
    CartSummary? Cart = null,
    Dictionary<string, string[]>? Errors = null);

using System.Text.Json.Serialization;

namespace Dumbo.Api.Contracts;

/// <summary>
/// Request body for <c>PUT /api/cart/items/{productId}</c>. Carries only the new quantity;
/// the product comes from the route and the owner from the authentication token. Any extra
/// properties (such as clientId or price) are ignored. Strict mode rejects strings ("2"),
/// decimals (1.5), or out-of-range numbers as invalid rather than coercing them silently.
/// </summary>
public sealed record UpdateCartItemRequest(
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Quantity);
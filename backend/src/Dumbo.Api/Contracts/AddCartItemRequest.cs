using System.Text.Json.Serialization;

namespace Dumbo.Api.Contracts;

public sealed record AddCartItemRequest(
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? ProductId,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Quantity);

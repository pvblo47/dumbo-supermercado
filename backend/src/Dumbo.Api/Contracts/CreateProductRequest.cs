using System.Text.Json.Serialization;

namespace Dumbo.Api.Contracts;

/// <summary>
/// Request payload for manual product creation. Numeric fields use strict JSON parsing
/// so string values (such as "1190") are rejected with 400 instead of coerced silently. Omitted
/// fields arrive as <c>null</c> and are reported as required by the use case.
/// </summary>
public sealed record CreateProductRequest(
    string? Sku,
    string? Name,
    string? Description,
    string? Category,
    string? Presentation,
    string? UnitOfMeasure,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] decimal? Price,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? Stock,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? StockMin,
    string? ImageUrl);

/// <summary>
/// Closed option lists needed by the product creation form
/// </summary>
public sealed record ProductFormOptions(IReadOnlyList<string> Categories, IReadOnlyList<string> Units);
namespace Dumbo.Domain.Entities;

/// <summary>
/// Catalog product entity. RF-004 defines its fields: unique SKU, name, description, category,
/// price in CLP, initial stock, minimum (critical) stock threshold, unit of measure, and image.
/// </summary>
public sealed class Product
{
    public int Id { get; init; }
    public required string Sku { get; init; }
    public required string Name { get; init; }

    /// <summary>
    /// Detailed description or notes for the product, optional.
    /// </summary>
    public string? Description { get; init; }

    public required string Category { get; init; }

    /// <summary>
    /// Customer-facing sales format (for example, "1 kg" or "500 g").
    /// </summary>
    public required string Presentation { get; init; }

    /// <summary>
    /// Unit of measure from the application's closed list. Products created prior to
    /// this column default to <c>"Unidad"</c> via the migration default value.
    /// </summary>
    public string UnitOfMeasure { get; init; } = "Unidad";

    public decimal Price { get; init; }
    public int Stock { get; init; }
    public int StockMin { get; init; }
    public string? ImageUrl { get; init; }
}
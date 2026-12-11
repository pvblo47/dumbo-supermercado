using Dumbo.Application.Products;

namespace Dumbo.Api.Tests;

/// <summary>
/// RF-004 business rule unit tests for a product, with no database required
/// </summary>
public sealed class ProductRulesTests
{
    internal static ProductInput Valid() => new(
        Sku: "pan-001", Name: "  Pan integral  ", Description: "  Pan de molde  ", Category: "lacteos",
        Presentation: null, UnitOfMeasure: "unidad", Price: 2490m, Stock: 12, StockMin: 3,
        ImageUrl: "/api/media/products/pan.jpg");

    [Fact]
    public void A_valid_product_is_normalized()
    {
        var result = ProductRules.Validate(Valid());

        Assert.Empty(result.Errors);
        var product = result.Product!;
        Assert.Equal("PAN-001", product.Sku);
        Assert.Equal("Pan integral", product.Name);
        Assert.Equal("Pan de molde", product.Description);
         // "lacteos" resolves to its canonical name
        Assert.Equal("Lácteos", product.Category);  
        Assert.Equal("Unidad", product.UnitOfMeasure);
        // When presentation is omitted, falls back to unit
        Assert.Equal("Unidad", product.Presentation); 
        Assert.Equal(2490m, product.Price);
        Assert.Equal(3, product.StockMin);
    }

    [Fact]
    public void Every_field_error_is_reported_at_once()
    {
        var result = ProductRules.Validate(new ProductInput(null, null, null, null, null, null, null, null, null, null));

        Assert.Null(result.Product);
        Assert.Equal(
            ["category", "name", "price", "sku", "stock", "stockMin", "unitOfMeasure"],
            result.Errors.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1190.5)]
    [InlineData(100000000)]
    public void Prices_must_be_whole_pesos_greater_than_zero(double price)
    {
        var result = ProductRules.Validate(ProductRulesTests.Valid() with { Price = (decimal)price });

        Assert.Null(result.Product);
        Assert.Contains("price", result.Errors.Keys);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-100)]
    public void Stock_and_minimum_must_not_be_negative(int value)
    {
        var result = ProductRules.Validate(Valid() with { Stock = value, StockMin = value });

        Assert.Contains("stock", result.Errors.Keys);
        Assert.Contains("stockMin", result.Errors.Keys);
    }

    [Fact]
    public void Zero_stock_and_zero_minimum_are_valid()
    {
        var result = ProductRules.Validate(Valid() with { Stock = 0, StockMin = 0 });

        Assert.Empty(result.Errors);
    }

    [Theory]
    [InlineData("PAN 001")]
    [InlineData("Ñandú-1")]
    [InlineData("SKU/1")]
    [InlineData("   ")]
    public void Invalid_skus_are_rejected(string sku)
    {
        var result = ProductRules.Validate(Valid() with { Sku = sku });

        Assert.Contains("sku", result.Errors.Keys);
    }

    [Fact]
    public void A_sku_longer_than_80_characters_is_rejected()
    {
        var result = ProductRules.Validate(Valid() with { Sku = new string('A', 81) });

        Assert.Contains("sku", result.Errors.Keys);
    }

    [Theory]
    [InlineData("Ropa")]
    [InlineData("")]
    public void Categories_must_belong_to_the_list(string category)
    {
        var result = ProductRules.Validate(Valid() with { Category = category });

        Assert.Contains("category", result.Errors.Keys);
    }

    [Fact]
    public void The_unit_must_belong_to_the_list()
    {
        var result = ProductRules.Validate(Valid() with { UnitOfMeasure = "Caja" });

        Assert.Contains("unitOfMeasure", result.Errors.Keys);
    }

    [Theory]
    [InlineData("https://cdn.example.cl/pan.jpg")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("/imagenes/a.jpg")]
    [InlineData("/api/media/products/../secreto.jpg")]
    [InlineData("/api/media/products/foto.gif")]
    [InlineData("/api/media/products/Foto.JPG")]
    [InlineData("no es una url")]
    public void Only_references_to_uploaded_images_are_accepted(string url)
    {
        var result = ProductRules.Validate(Valid() with { ImageUrl = url });

        Assert.Contains("imageUrl", result.Errors.Keys);
    }

    [Fact]
    public void Optional_fields_may_be_empty()
    {
        var result = ProductRules.Validate(Valid() with { Description = " ", Presentation = "", ImageUrl = null });

        Assert.Empty(result.Errors);
        Assert.Null(result.Product!.Description);
        Assert.Null(result.Product.ImageUrl);
    }
}
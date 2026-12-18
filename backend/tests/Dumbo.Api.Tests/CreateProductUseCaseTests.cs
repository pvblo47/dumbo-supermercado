using Dumbo.Application.Abstractions;
using Dumbo.Application.Products;

namespace Dumbo.Api.Tests;

/// <summary>
/// Unit tests for the manual product creation use case using in-memory stores
/// </summary>
public sealed class CreateProductUseCaseTests
{
    private sealed class FakeProductStore : IProductAdminStore
    {
        public List<ValidatedProduct> Saved { get; } = [];

        public Task<ProductDetail?> AddAsync(ValidatedProduct product, CancellationToken cancellationToken)
        {
            if (Saved.Any(existing => existing.Sku == product.Sku))
                return Task.FromResult<ProductDetail?>(null);

            Saved.Add(product);
            return Task.FromResult<ProductDetail?>(new ProductDetail(
                Saved.Count, product.Sku, product.Name, product.Description, product.Category,
                product.Presentation, product.UnitOfMeasure, product.Price, product.Stock,
                product.StockMin, product.ImageUrl));
        }
               public Task<IReadOnlyList<ProductDetail>> GetStockAlertsAsync(
            CancellationToken cancellationToken)
        {
            IReadOnlyList<ProductDetail> alerts = Saved
                .Select((product, index) => new ProductDetail(
                    index + 1,
                    product.Sku,
                    product.Name,
                    product.Description,
                    product.Category,
                    product.Presentation,
                    product.UnitOfMeasure,
                    product.Price,
                    product.Stock,
                    product.StockMin,
                    product.ImageUrl))
                .Where(product => product.Stock <= product.StockMin)
                .ToList();

            return Task.FromResult(alerts);
        }
    }

    [Fact]
    public async Task A_valid_product_is_created()
    {
        var store = new FakeProductStore();

        var result = await new CreateProductUseCase(store, new FakeProductImageStore("pan.jpg"))
            .ExecuteAsync(ProductRulesTests.Valid(), CancellationToken.None);

        Assert.Equal(CreateProductOutcome.Created, result.Outcome);
        Assert.Equal("PAN-001", result.Product!.Sku);
        Assert.Equal("/api/media/products/pan.jpg", result.Product.ImageUrl);
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task A_repeated_sku_is_rejected_with_the_exact_message()
    {
        var store = new FakeProductStore();
        var useCase = new CreateProductUseCase(store, new FakeProductImageStore("pan.jpg"));
        await useCase.ExecuteAsync(ProductRulesTests.Valid(), CancellationToken.None);

        var result = await useCase.ExecuteAsync(ProductRulesTests.Valid(), CancellationToken.None);

        Assert.Equal(CreateProductOutcome.SkuTaken, result.Outcome);
        Assert.Equal("El SKU ya se encuentra registrado", Assert.Single(result.Errors!["sku"]));
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task Invalid_data_never_reaches_the_store()
    {
        var store = new FakeProductStore();

        var result = await new CreateProductUseCase(store, new FakeProductImageStore("pan.jpg"))
            .ExecuteAsync(ProductRulesTests.Valid() with { Price = 0 }, CancellationToken.None);

        Assert.Equal(CreateProductOutcome.Invalid, result.Outcome);
        Assert.Contains("price", result.Errors!.Keys);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task An_image_that_was_never_uploaded_is_rejected()
    {
        var store = new FakeProductStore();

        // The image store has no files: "pan.jpg" was never uploaded.
        var result = await new CreateProductUseCase(store, new FakeProductImageStore())
            .ExecuteAsync(ProductRulesTests.Valid(), CancellationToken.None);

        Assert.Equal(CreateProductOutcome.Invalid, result.Outcome);
        Assert.Equal(CreateProductUseCase.ImageNotUploadedMessage, Assert.Single(result.Errors!["imageUrl"]));
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task A_product_without_image_does_not_need_one()
    {
        var store = new FakeProductStore();

        var result = await new CreateProductUseCase(store, new FakeProductImageStore())
            .ExecuteAsync(ProductRulesTests.Valid() with { ImageUrl = null }, CancellationToken.None);

        Assert.Equal(CreateProductOutcome.Created, result.Outcome);
    }
}
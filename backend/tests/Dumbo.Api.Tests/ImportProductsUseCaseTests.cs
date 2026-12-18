using Dumbo.Application.Abstractions;
using Dumbo.Application.Products.Import;

namespace Dumbo.Api.Tests;

/// <summary>
/// Confirming a bulk import: all-or-nothing persistence, and re-validating if another user claims an SKU
/// </summary>
public sealed class ImportProductsUseCaseTests
{
    private sealed class FakeReader(ImportFileReadResult result) : IProductImportFileReader
    {
        public Task<ImportFileReadResult> ReadAsync(
            Stream content, ImportFileFormat format, CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class FakeSkuLookup : IProductSkuLookup
    {
        public HashSet<string> Existing { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlySet<string>> FindExistingAsync(
            IReadOnlyCollection<string> skus, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(skus
                .Where(Existing.Contains).Select(sku => sku.ToUpperInvariant()).ToHashSet());
    }

    private sealed class FakeBatchStore(Func<bool> accepts) : IProductBatchStore
    {
        public int Calls { get; private set; }
        public List<ValidatedProduct> Saved { get; } = [];

        public Task<bool> AddRangeAsync(IReadOnlyList<ValidatedProduct> products, CancellationToken cancellationToken)
        {
            Calls++;
            if (!accepts())
                return Task.FromResult(false);

            Saved.AddRange(products);
            return Task.FromResult(true);
        }
    }

    private static ImportRow Row(int number, string price = "1500") =>
        new(number, [$"SKU-{number}", "Pan integral", "", "Panadería", "", "Unidad", price, "10", "2", ""], false);

    private static ImportProductsUseCase Build(
        ImportFileReadResult read, FakeSkuLookup lookup, FakeBatchStore store) =>
        new(new ValidateProductImportUseCase(new FakeReader(read), lookup, new FakeProductImageStore()), store);

    private static Task<ProductImportResult> RunAsync(ImportProductsUseCase useCase) =>
        useCase.ExecuteAsync(Stream.Null, ImportFileFormat.Csv, CancellationToken.None);

    [Fact]
    public async Task A_valid_file_saves_every_product_in_one_batch()
    {
        var store = new FakeBatchStore(() => true);
        var useCase = Build(ImportFileReadResult.Success([Row(2), Row(3), Row(4)]), new FakeSkuLookup(), store);

        var result = await RunAsync(useCase);

        Assert.Equal(ProductImportOutcome.Imported, result.Outcome);
        Assert.Equal(3, result.ImportedCount);
        Assert.Equal(1, store.Calls);
        Assert.Equal(3, store.Saved.Count);
    }

    [Fact]
    public async Task One_bad_row_saves_nothing_not_even_the_good_ones()
    {
        var store = new FakeBatchStore(() => true);
        var useCase = Build(
            ImportFileReadResult.Success([Row(2), Row(3, price: "abc"), Row(4)]), new FakeSkuLookup(), store);

        var result = await RunAsync(useCase);

        Assert.Equal(ProductImportOutcome.HasErrors, result.Outcome);
        Assert.Equal("Fila 3: Precio no numérico", Assert.Single(result.Report!.Errors).Message);
        Assert.Equal(0, store.Calls);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task A_file_level_problem_saves_nothing()
    {
        var store = new FakeBatchStore(() => true);
        var useCase = Build(ImportFileReadResult.Failure("Los encabezados del archivo no coinciden"),
            new FakeSkuLookup(), store);

        var result = await RunAsync(useCase);

        Assert.Equal(ProductImportOutcome.InvalidFile, result.Outcome);
        Assert.Contains("encabezados", result.FileError);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task If_a_sku_is_taken_between_validating_and_saving_the_file_is_checked_again_and_nothing_is_saved()
    {
        var lookup = new FakeSkuLookup();
        // Simulates another user creating SKU-3 right as the batch attempts to persist.
        var store = new FakeBatchStore(() =>
        {
            lookup.Existing.Add("SKU-3");
            return false;
        });
        var useCase = Build(ImportFileReadResult.Success([Row(2), Row(3)]), lookup, store);

        var result = await RunAsync(useCase);

        Assert.Equal(ProductImportOutcome.HasErrors, result.Outcome);
        var error = Assert.Single(result.Report!.Errors);
        Assert.Equal("Fila 3: El SKU ya se encuentra registrado", error.Message);
        Assert.Equal(1, store.Calls);
        Assert.Empty(store.Saved);
    }
}
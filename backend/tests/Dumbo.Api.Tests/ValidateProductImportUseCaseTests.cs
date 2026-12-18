using Dumbo.Application.Abstractions;
using Dumbo.Application.Products.Import;

namespace Dumbo.Api.Tests;

/// <summary>
/// Unit tests for <see cref="ValidateProductImportUseCase"/> using in-memory test doubles
/// for file reading, SKU lookup, and product image storage.
/// </summary>
public sealed class ValidateProductImportUseCaseTests
{
    private sealed class FakeReader(ImportFileReadResult result) : IProductImportFileReader
    {
        public Task<ImportFileReadResult> ReadAsync(
            Stream content, ImportFileFormat format, CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class FakeSkuLookup(params string[] existing) : IProductSkuLookup
    {
        public Task<IReadOnlySet<string>> FindExistingAsync(
            IReadOnlyCollection<string> skus, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(skus
                .Where(sku => existing.Contains(sku, StringComparer.OrdinalIgnoreCase))
                .Select(sku => sku.ToUpperInvariant()).ToHashSet());
    }

    // Cell order mirrors the official bulk-import template column layout.
    private static ImportRow Row(
        int number, string? sku = null, string name = "Pan integral", string description = "",
        string category = "Panadería", string presentation = "", string unit = "Unidad", string price = "1500",
        string stock = "10", string stockMin = "2", string image = "") =>
        new(number, [sku ?? $"SKU-{number}", name, description, category, presentation, unit, price, stock, stockMin, image], false);

    private static Task<ProductImportReport> RunAsync(
        ImportRow[] rows, string[]? existingSkus = null, string[]? uploadedImages = null) =>
        new ValidateProductImportUseCase(
            new FakeReader(ImportFileReadResult.Success(rows)),
            new FakeSkuLookup(existingSkus ?? []),
            new FakeProductImageStore(uploadedImages ?? []))
        .ExecuteAsync(Stream.Null, ImportFileFormat.Csv, CancellationToken.None);

    [Fact]
    public async Task A_file_with_correct_rows_is_valid_and_returns_the_normalized_products()
    {
        var report = await RunAsync([Row(2, sku: "pan-1", category: "panaderia"), Row(3), Row(5)]);

        Assert.Equal(ImportValidationOutcome.Valid, report.Outcome);
        Assert.Equal(3, report.TotalRows);
        Assert.Equal(3, report.Products.Count);
        Assert.Empty(report.Errors);
        Assert.Equal("PAN-1", report.Products[0].Sku);
        Assert.Equal("Panadería", report.Products[0].Category);
    }

    [Fact]
    public async Task Every_problem_is_reported_with_row_column_and_reason()
    {
        var report = await RunAsync(
        [
            Row(2),
            Row(3, price: "abc"),
            Row(4, category: "Ropa", stock: "-1", image: "no-subida.png")
        ]);

        Assert.Equal(ImportValidationOutcome.HasErrors, report.Outcome);
        Assert.Empty(report.Products);
        Assert.DoesNotContain(report.Errors, error => error.Row == 2);
        Assert.Equal("Fila 3: Precio no numérico", report.Errors.Single(error => error.Row == 3).Message);
        Assert.Equal(
            new string?[] { "Categoria", "StockInicial", "Imagen" },
            report.Errors.Where(error => error.Row == 4).Select(error => error.Column).ToArray());
    }

    [Fact]
    public async Task Numbers_with_decimals_or_thousand_separators_are_rejected_with_a_clear_reason()
    {
        var report = await RunAsync(
        [
            // "1.890" parses as 1.89 under invariant decimal parsing, triggering the whole-CLP rule.
            Row(2, price: "1.890"),
            // Comma thousands separators are rejected as non-numeric.
            Row(3, price: "1,890"),
            Row(4, stock: "5.5")
        ]);

        Assert.Contains("pesos chilenos enteros", report.Errors.Single(error => error.Row == 2).Reason);
        Assert.Equal("Precio no numérico", report.Errors.Single(error => error.Row == 3).Reason);
        Assert.Equal("Stock inicial debe ser un número entero", report.Errors.Single(error => error.Row == 4).Reason);
    }

    [Fact]
    public async Task A_sku_repeated_inside_the_file_is_reported_on_the_later_row()
    {
        var report = await RunAsync([Row(2, sku: "pan-1"), Row(3), Row(4, sku: "PAN-1")]);

        var error = Assert.Single(report.Errors);
        Assert.Equal(4, error.Row);
        Assert.Equal("SKU", error.Column);
        Assert.Equal("El SKU está repetido en el archivo (ya aparece en la fila 2)", error.Reason);
    }

    [Fact]
    public async Task A_sku_already_in_the_catalog_uses_the_exact_message_of_the_manual_form()
    {
        var report = await RunAsync([Row(2, sku: "PAN-1")], existingSkus: ["pan-1"]);

        var error = Assert.Single(report.Errors);
        Assert.Equal("Fila 2: El SKU ya se encuentra registrado", error.Message);
    }

    [Fact]
    public async Task A_referenced_image_must_already_be_uploaded_and_is_matched_by_normalized_name()
    {
        var report = await RunAsync([Row(2, image: "Pan.JPG")], uploadedImages: ["pan.jpg"]);

        Assert.Equal(ImportValidationOutcome.Valid, report.Outcome);
        Assert.Equal("/api/media/products/pan.jpg", report.Products.Single().ImageUrl);
    }

    [Fact]
    public async Task A_row_with_data_outside_the_template_columns_is_flagged()
    {
        var row = Row(2) with { HasExtraCells = true };

        var report = await RunAsync([row]);

        var error = Assert.Single(report.Errors);
        Assert.Null(error.Column);
        Assert.Contains("más columnas", error.Reason);
    }

    [Fact]
    public async Task The_report_lists_at_most_200_errors_but_counts_all_of_them()
    {
        var rows = Enumerable.Range(2, 250).Select(number => Row(number, price: "abc")).ToArray();

        var report = await RunAsync(rows);

        Assert.Equal(250, report.TotalErrors);
        Assert.Equal(200, report.Errors.Count);
    }

    [Fact]
    public async Task File_level_problems_are_returned_as_an_invalid_file()
    {
        var useCase = new ValidateProductImportUseCase(
            new FakeReader(ImportFileReadResult.Failure("Los encabezados del archivo no coinciden")),
            new FakeSkuLookup(), new FakeProductImageStore());

        var report = await useCase.ExecuteAsync(Stream.Null, ImportFileFormat.Xlsx, CancellationToken.None);

        Assert.Equal(ImportValidationOutcome.InvalidFile, report.Outcome);
        Assert.Contains("encabezados", report.FileError);
    }

    [Fact]
    public async Task A_file_with_only_the_header_is_rejected()
    {
        var report = await RunAsync([]);

        Assert.Equal(ImportValidationOutcome.InvalidFile, report.Outcome);
    }
}
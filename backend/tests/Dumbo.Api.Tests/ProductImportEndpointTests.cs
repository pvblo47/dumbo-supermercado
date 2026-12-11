using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dumbo.Application.Products.Import;
using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

/// <summary>
/// End-to-end integration tests for bulk-import template downloads and dry-run file validation
/// against a real PostgreSQL database (verifying that no rows are persisted).
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class ProductImportEndpointTests
{
    private static readonly string Header = string.Join(';', ProductImportTemplate.Headers);

    private static string NewSku() => $"IMP-{Guid.NewGuid():N}".ToUpperInvariant();

    // Builds a valid semicolon-delimited CSV row matching the official template column order.
    private static string Line(string sku, string price = "1500", string category = "Despensa") =>
        $"{sku};Producto {sku};;{category};;Unidad;{price};10;2;";

    // Encodes lines as UTF-8 with BOM to mirror standard Excel CSV exports.
    private static byte[] Csv(params string[] lines) =>
        [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(string.Join("\r\n", lines))];

    // Submits a multipart/form-data request with the given payload to the validation endpoint.
    private static async Task<HttpResponseMessage> ValidateAsync(HttpClient client, string fileName, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", fileName);
        return await client.PostAsync("/api/products/import/validate", form);
    }

    // Queries the database directly to confirm how many of the tested SKUs were persisted.
    private static async Task<int> CountProductsAsync(CartEndpointTests.Scenario env, params string[] skus)
    {
        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        return await db.Set<Product>().CountAsync(product => skus.Contains(product.Sku));
    }

    [PostgresFact]
    public async Task The_official_template_can_be_downloaded_as_xlsx_or_csv()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);

        using var xlsx = await worker.GetAsync("/api/products/import/template");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            xlsx.Content.Headers.ContentType?.MediaType);
        Assert.Equal("plantilla-productos.xlsx", xlsx.Content.Headers.ContentDisposition?.FileName);
        var bytes = await xlsx.Content.ReadAsByteArrayAsync();
        // Verify the ZIP magic bytes ('PK') expected at the start of a valid .xlsx package.
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);

        using var csv = await worker.GetAsync("/api/products/import/template?format=csv");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith(Header, (await csv.Content.ReadAsStringAsync()).TrimStart('\uFEFF'));

        using var invalid = await worker.GetAsync("/api/products/import/template?format=pdf");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [PostgresFact]
    public async Task A_correct_file_is_valid_and_nothing_is_saved()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        string[] skus = [NewSku(), NewSku()];

        using var response = await ValidateAsync(worker, "productos.csv", Csv(Header, Line(skus[0]), Line(skus[1])));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("valid").GetBoolean());
        Assert.Equal(2, body.GetProperty("totalRows").GetInt32());
        Assert.Equal(2, body.GetProperty("productCount").GetInt32());
        Assert.Empty(body.GetProperty("errors").EnumerateArray());
        Assert.Equal(0, await CountProductsAsync(env, skus));
    }

    [PostgresFact]
    public async Task A_file_with_errors_lists_each_row_and_reason_and_saves_nothing()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        string[] skus = [NewSku(), NewSku(), NewSku()];

        using var response = await ValidateAsync(worker, "productos.csv",
            Csv(Header, Line(skus[0]), Line(skus[1], price: "abc"), Line(skus[2], category: "Ropa")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("valid").GetBoolean());
        Assert.Equal(0, body.GetProperty("productCount").GetInt32());
        Assert.Equal(2, body.GetProperty("totalErrors").GetInt32());

        var errors = body.GetProperty("errors").EnumerateArray().ToArray();
        Assert.Equal(3, errors[0].GetProperty("row").GetInt32());
        Assert.Equal("Precio", errors[0].GetProperty("column").GetString());
        Assert.Equal("Fila 3: Precio no numérico", errors[0].GetProperty("message").GetString());
        Assert.Equal(4, errors[1].GetProperty("row").GetInt32());
        Assert.Equal("Categoria", errors[1].GetProperty("column").GetString());

        // Validation is strictly read-only: even valid rows in an invalid file are never persisted.
        Assert.Equal(0, await CountProductsAsync(env, skus));
    }

    [PostgresFact]
    public async Task A_sku_that_already_exists_in_the_catalog_is_reported_with_the_exact_message()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();
        using var created = await worker.PostAsJsonAsync("/api/products", new
        {
            sku, name = "Existente", category = "Despensa", unitOfMeasure = "Unidad", price = 1000, stock = 1, stockMin = 0
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var response = await ValidateAsync(worker, "productos.csv", Csv(Header, Line(sku.ToLowerInvariant())));

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal("Fila 2: El SKU ya se encuentra registrado", error.GetProperty("message").GetString());
    }

    [PostgresFact]
    public async Task File_level_problems_are_rejected_before_looking_at_the_rows()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);

        using var wrongType = await ValidateAsync(worker, "productos.txt", Csv(Header));
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        Assert.Equal("INVALID_IMPORT_FILE",
            (await wrongType.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        using var wrongHeaders = await ValidateAsync(worker, "productos.csv", Csv("SKU;Producto", "A-1;Pan"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongHeaders.StatusCode);

        using var tooLarge = await ValidateAsync(worker, "grande.csv", new byte[ProductImportTemplate.MaxFileBytes + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        Assert.Equal("IMPORT_FILE_TOO_LARGE",
            (await tooLarge.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [PostgresFact]
    public async Task Only_staff_can_download_the_template_or_validate_files()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();

        using var anonymous = env.Factory.CreateClient();
        using var noToken = await anonymous.GetAsync("/api/products/import/template");
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);

        using var customer = env.CreateClient(env.Customer);
        using var forbiddenTemplate = await customer.GetAsync("/api/products/import/template");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenTemplate.StatusCode);
        using var forbiddenValidate = await ValidateAsync(customer, "productos.csv", Csv(Header, Line(NewSku())));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenValidate.StatusCode);
    }
}
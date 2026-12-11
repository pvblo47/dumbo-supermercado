using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dumbo.Application.Abstractions;
using Dumbo.Application.Products;
using Dumbo.Application.Products.Import;
using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

/// <summary>
/// End-to-end bulk import confirmation: persists the entire batch or saves nothing at all
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class ProductImportConfirmEndpointTests
{
    private static readonly string Header = string.Join(';', ProductImportTemplate.Headers);

    private static string NewSku() => $"IMP-{Guid.NewGuid():N}".ToUpperInvariant();

    private static string Line(string sku, string price = "1500") =>
        $"{sku};Producto {sku};;Despensa;;Unidad;{price};10;2;";

    private static byte[] Csv(params string[] lines) =>
        [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(string.Join("\r\n", lines))];

    private static async Task<HttpResponseMessage> ImportAsync(HttpClient client, string fileName, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", fileName);
        return await client.PostAsync("/api/products/import", form);
    }

    private static async Task<int> CountProductsAsync(CartEndpointTests.Scenario env, params string[] skus)
    {
        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        return await db.Set<Product>().CountAsync(product => skus.Contains(product.Sku));
    }

    [PostgresFact]
    public async Task A_correct_file_saves_the_whole_batch()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        string[] skus = [NewSku(), NewSku(), NewSku()];

        using var response = await ImportAsync(worker, "productos.csv", Csv(Header, Line(skus[0]), Line(skus[1]), Line(skus[2])));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, body.GetProperty("imported").GetInt32());
        Assert.Equal(3, await CountProductsAsync(env, skus));
    }

    [PostgresFact]
    public async Task One_bad_row_returns_422_with_the_report_and_saves_nothing()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        string[] skus = [NewSku(), NewSku(), NewSku()];

        using var response = await ImportAsync(worker, "productos.csv",
            Csv(Header, Line(skus[0]), Line(skus[1], price: "abc"), Line(skus[2])));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("valid").GetBoolean());
        var error = Assert.Single(body.GetProperty("errors").EnumerateArray());
        Assert.Equal("Fila 3: Precio no numérico", error.GetProperty("message").GetString());
        Assert.Equal(0, await CountProductsAsync(env, skus));
    }

    [PostgresFact]
    public async Task A_sku_already_in_the_catalog_returns_422_and_the_rest_of_the_file_is_not_saved()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        string[] skus = [NewSku(), NewSku()];
        using var created = await worker.PostAsJsonAsync("/api/products", new
        {
            sku = skus[0], name = "Existente", category = "Despensa", unitOfMeasure = "Unidad", price = 1000, stock = 1, stockMin = 0
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var response = await ImportAsync(worker, "productos.csv", Csv(Header, Line(skus[0]), Line(skus[1])));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(1, await CountProductsAsync(env, skus)); // only the pre-existing one
    }

    [PostgresFact]
    public async Task The_database_rolls_back_the_whole_batch_when_two_products_share_a_sku()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        var sku = NewSku();
        var other = NewSku();

        static ValidatedProduct Valid(string sku) => ProductRules.Validate(new ProductInput(
            sku, $"Producto {sku}", "", "Despensa", "", "Unidad", 1500m, 10, 2, null)).Product!;

        await using var scope = env.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IProductBatchStore>();

        // The third product repeats the first product's SKU: the unique constraint must roll back all three.
        var saved = await store.AddRangeAsync([Valid(sku), Valid(other), Valid(sku)], CancellationToken.None);

        Assert.False(saved);
        Assert.Equal(0, await CountProductsAsync(env, sku, other));
    }

    [PostgresFact]
    public async Task File_level_problems_and_missing_permissions_are_rejected_before_saving()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();

        using var wrongType = await ImportAsync(worker, "productos.txt", Csv(Header, Line(sku)));
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);

        using var wrongHeaders = await ImportAsync(worker, "productos.csv", Csv("SKU;Producto", $"{sku};Pan"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongHeaders.StatusCode);
        Assert.Equal("INVALID_IMPORT_FILE",
            (await wrongHeaders.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        using var tooLarge = await ImportAsync(worker, "grande.csv", new byte[ProductImportTemplate.MaxFileBytes + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);

        using var customer = env.CreateClient(env.Customer);
        using var forbidden = await ImportAsync(customer, "productos.csv", Csv(Header, Line(sku)));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var anonymous = env.Factory.CreateClient();
        using var unauthorized = await ImportAsync(anonymous, "productos.csv", Csv(Header, Line(sku)));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        Assert.Equal(0, await CountProductsAsync(env, sku));
    }
}
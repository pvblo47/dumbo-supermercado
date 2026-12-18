using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

/// <summary>
/// End-to-end tests for manual product creation against a real PostgreSQL instance:
/// role authorization, persistence and normalization, duplicate SKUs (including concurrent request
/// races), and ensuring invalid payloads leave no rows behind.
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class ProductCreateEndpointTests
{
    private static string NewSku() => $"PRD-{Guid.NewGuid():N}".ToUpperInvariant();

    private static object ValidBody(string sku) => new
    {
        sku,
        name = "Leche entera 1 L",
        description = "Leche entera UHT",
        category = "Lácteos",
        presentation = "1 litro",
        unitOfMeasure = "Litro",
        price = 1190,
        stock = 24,
        stockMin = 6
    };

    private static async Task<User> AddAdminAsync(CartEndpointTests.Scenario env)
    {
        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var admin = new User
        {
            Email = $"admin-{Guid.NewGuid():N}@example.test",
            FirstName = "Admin",
            LastName = "Productos",
            Phone = "+56912345678",
            Role = UserRole.Admin,
            Status = UserStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        db.Add(admin);
        await db.SaveChangesAsync();
        return admin;
    }

    private static async Task<int> CountAsync(CartEndpointTests.Scenario env, string sku)
    {
        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        return await db.Set<Product>().CountAsync(product => product.Sku == sku);
    }

    [PostgresFact]
    public async Task A_worker_creates_a_product_that_is_stored_normalized_and_listed_publicly()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();

        // SKU sent in lowercase is persisted in uppercase.
        using var response = await worker.PostAsJsonAsync("/api/products", ValidBody(sku.ToLowerInvariant()));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(sku, body.GetProperty("sku").GetString());
        Assert.Equal("Lácteos", body.GetProperty("category").GetString());
        Assert.Equal("Litro", body.GetProperty("unitOfMeasure").GetString());
        Assert.Equal(1190m, body.GetProperty("price").GetDecimal());
        Assert.Equal(24, body.GetProperty("stock").GetInt32());
        Assert.Equal(6, body.GetProperty("stockMin").GetInt32());

        await using (var scope = env.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
            var stored = await db.Set<Product>().AsNoTracking().SingleAsync(product => product.Sku == sku);
            Assert.Equal("Leche entera UHT", stored.Description);
            Assert.Equal(6, stored.StockMin);
        }

        // Public catalog now lists the product, without internal fields like stockMin.
        using var anonymous = env.Factory.CreateClient();
        var catalog = await anonymous.GetFromJsonAsync<JsonElement>("/api/products");
        var listed = catalog.EnumerateArray().Single(item => item.GetProperty("sku").GetString() == sku);
        Assert.False(listed.TryGetProperty("stockMin", out _));
    }

    [PostgresFact]
    public async Task An_administrator_can_also_create_products()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        var admin = await AddAdminAsync(env);
        using var client = env.CreateClient(admin);

        using var response = await client.PostAsJsonAsync("/api/products", ValidBody(NewSku()));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_repeated_sku_is_rejected_even_with_different_letter_case()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();
        using var first = await worker.PostAsJsonAsync("/api/products", ValidBody(sku));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var duplicate = await worker.PostAsJsonAsync("/api/products", ValidBody(sku.ToLowerInvariant()));

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType?.MediaType);
        var problem = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SKU_ALREADY_REGISTERED", problem.GetProperty("code").GetString());
        Assert.Equal("El SKU ya se encuentra registrado", problem.GetProperty("title").GetString());
        Assert.Equal("El SKU ya se encuentra registrado", problem.GetProperty("errors").GetProperty("sku")[0].GetString());
        Assert.Equal(1, await CountAsync(env, sku));
    }

    [PostgresFact]
    public async Task Simultaneous_creations_of_the_same_sku_leave_exactly_one_product()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => worker.PostAsJsonAsync("/api/products", ValidBody(sku))));
        try
        {
            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
            Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }

        Assert.Equal(1, await CountAsync(env, sku));
    }

    [PostgresFact]
    public async Task Invalid_data_reports_every_field_and_stores_nothing()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();

        using var response = await worker.PostAsJsonAsync("/api/products", new
        {
            sku,
            name = "",
            category = "Ropa",
            unitOfMeasure = "Litro",
            price = 0,
            stock = -1
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_ERROR", problem.GetProperty("code").GetString());
        var errors = problem.GetProperty("errors");
        foreach (var field in new[] { "name", "category", "price", "stock", "stockMin" })
            Assert.True(errors.TryGetProperty(field, out _), $"Falta el error del campo {field}");
        Assert.False(errors.TryGetProperty("sku", out _));
        Assert.Equal(0, await CountAsync(env, sku));
    }

    [PostgresFact]
    public async Task Numbers_sent_as_text_are_rejected()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var worker = env.CreateClient(env.Worker);
        var sku = NewSku();

        using var response = await worker.PostAsJsonAsync("/api/products", new
        {
            sku, name = "Pan", category = "Panadería", unitOfMeasure = "Unidad",
            price = "1190", stock = 1, stockMin = 0
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAsync(env, sku));
    }

    [PostgresFact]
    public async Task Only_staff_can_create_products_or_read_the_form_options()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        var sku = NewSku();

        using var anonymous = env.Factory.CreateClient();
        using var noToken = await anonymous.PostAsJsonAsync("/api/products", ValidBody(sku));
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);

        // Authenticated Customer role cannot manage the catalog.
        using var customer = env.CreateClient(env.Customer);
        using var forbidden = await customer.PostAsJsonAsync("/api/products", ValidBody(sku));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var forbiddenOptions = await customer.GetAsync("/api/products/options");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenOptions.StatusCode);
        Assert.Equal(0, await CountAsync(env, sku));

        using var worker = env.CreateClient(env.Worker);
        var options = await worker.GetFromJsonAsync<JsonElement>("/api/products/options");
        Assert.Contains("Lácteos", options.GetProperty("categories").EnumerateArray().Select(item => item.GetString()));
        Assert.Contains("Litro", options.GetProperty("units").EnumerateArray().Select(item => item.GetString()));
    }
}
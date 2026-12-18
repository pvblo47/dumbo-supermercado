using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dumbo.Application.Abstractions;
using Dumbo.Application.Carts;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class CartEndpointTests
{
    [PostgresFact]
    public async Task A_cart_requires_a_customer_session_and_uses_only_its_owner()
    {
        await using var env = await Scenario.StartAsync();
        using var anonymous = env.Factory.CreateClient();
        using var staff = env.CreateClient(env.Worker);
        using var owner = env.CreateClient(env.Customer);
        using var other = env.CreateClient(env.OtherCustomer);

        using var unauthenticated = await anonymous.GetAsync("/api/cart");
        using var forbidden = await staff.PostAsJsonAsync("/api/cart/items", new { productId = env.Product.Id, quantity = 1 });
        using var emptyResponse = await owner.GetAsync("/api/cart");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, emptyResponse.StatusCode);
        Assert.True(emptyResponse.Headers.CacheControl?.NoStore);
        var empty = (await emptyResponse.Content.ReadFromJsonAsync<CartSummary>())!;
        Assert.Empty(empty.Items);
        Assert.Equal(0L, empty.ItemCount);
        Assert.Equal(0m, empty.Total);
        Assert.Equal("CLP", empty.Currency);
        Assert.Empty(await env.StoredLinesAsync());

        using var added = await owner.PostAsJsonAsync("/api/cart/items",
            new { productId = env.Product.Id, quantity = 2, clientId = env.OtherCustomer.Id });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.True(added.Headers.CacheControl?.NoStore);
        var cart = await owner.GetFromJsonAsync<CartSummary>("/api/cart");
        Assert.Equal(env.Product.Id, Assert.Single(cart!.Items).ProductId);
        Assert.Empty((await other.GetFromJsonAsync<CartSummary>("/api/cart"))!.Items);
        Assert.Equal(env.Customer.Id, Assert.Single(await env.StoredLinesAsync()).ClientId);
    }

    [PostgresFact]
    public async Task Adding_accumulates_units_and_overstock_leaves_the_cart_unchanged()
    {
        await using var env = await Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);

        using var first = await AddAsync(client, env.Product.Id, 2);
        using var second = await AddAsync(client, env.Product.Id, 1);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var cart = (await second.Content.ReadFromJsonAsync<CartSummary>())!;
        var line = Assert.Single(cart.Items);
        Assert.Equal(env.Product.Id, line.ProductId);
        Assert.Equal(env.Product.Sku, line.Sku);
        Assert.Equal(env.Product.Name, line.Name);
        Assert.Equal(env.Product.Presentation, line.Presentation);
        Assert.Null(line.ImageUrl);
        Assert.Equal(env.Product.Price, line.UnitPrice);
        Assert.Equal(12, line.AvailableStock);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(7470m, line.LineTotal);
        Assert.Equal(3L, cart.ItemCount);
        Assert.Equal(7470m, cart.Total);
        Assert.Equal("CLP", cart.Currency);

        using var conflict = await AddAsync(client, env.Product.Id, 10);
        using var overflow = await AddAsync(client, env.Product.Id, int.MaxValue);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, overflow.StatusCode);
        Assert.Equal("application/problem+json", conflict.Content.Headers.ContentType?.MediaType);
        var problem = await conflict.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("INSUFFICIENT_STOCK", problem.GetProperty("code").GetString());
        Assert.Equal("La cantidad seleccionada supera el stock disponible", problem.GetProperty("title").GetString());
        Assert.Equal(env.Product.Id, problem.GetProperty("productId").GetInt32());
        Assert.Equal(12, problem.GetProperty("availableStock").GetInt32());
        Assert.Equal(3, Assert.Single(await env.StoredLinesAsync()).Quantity);

        using var scope = env.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var product = db.Set<Product>().Where(p => p.Id == env.Product.Id);
        Assert.Equal(12, await product.Select(p => p.Stock).SingleAsync());
        await product.ExecuteUpdateAsync(change => change.SetProperty(p => p.Stock, 0).SetProperty(p => p.Price, 1250.50m));

        var afterChange = (await client.GetFromJsonAsync<CartSummary>("/api/cart"))!;
        var updated = Assert.Single(afterChange.Items);
        Assert.Equal(3, updated.Quantity);
        Assert.Equal(0, updated.AvailableStock);
        Assert.Equal(1250.50m, updated.UnitPrice);
        Assert.Equal(3751.50m, afterChange.Total);
        using var soldOut = await AddAsync(client, env.Product.Id, 1);
        Assert.Equal(HttpStatusCode.Conflict, soldOut.StatusCode);
        Assert.Equal(3, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    [PostgresFact]
    public async Task Invalid_or_unknown_products_do_not_create_a_line()
    {
        await using var env = await Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);

        using var missing = await client.PostAsJsonAsync("/api/cart/items", new { productId = env.Product.Id });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var validation = await missing.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_ERROR", validation.GetProperty("code").GetString());
        Assert.True(validation.GetProperty("errors").TryGetProperty("quantity", out _));

        foreach (var quantity in new[] { "null", "0", "-1", "1.5", "2147483648", "\"2\"" })
        {
            using var body = new StringContent(
                $$"""{"productId":{{env.Product.Id}},"quantity":{{quantity}}}""", Encoding.UTF8, "application/json");
            using var invalid = await client.PostAsync("/api/cart/items", body);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using var unknown = await AddAsync(client, int.MaxValue, 1);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var problem = await unknown.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("PRODUCT_NOT_FOUND", problem.GetProperty("code").GetString());
        Assert.Empty(await env.StoredLinesAsync());
    }

    [PostgresFact]
    public async Task Concurrent_adds_keep_one_line_and_only_accept_quantities_within_stock()
    {
        await using var env = await Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);

        var withinStock = await Task.WhenAll(AddAsync(client, env.Product.Id, 2), AddAsync(client, env.Product.Id, 3));
        foreach (var response in withinStock)
        {
            using var received = response;
            Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        }
        Assert.Equal(5, Assert.Single(await env.StoredLinesAsync()).Quantity);

        var exceedStock = await Task.WhenAll(AddAsync(client, env.Product.Id, 4), AddAsync(client, env.Product.Id, 4));
        using var left = exceedStock[0];
        using var right = exceedStock[1];
        Assert.Single(exceedStock, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(exceedStock, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(9, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    [PostgresFact]
    public async Task Deleting_a_customer_discards_the_cart_without_touching_another_customer()
    {
        await using var env = await Scenario.StartAsync();
        using var owner = env.CreateClient(env.Customer);
        using var other = env.CreateClient(env.OtherCustomer);
        using var staff = env.CreateClient(env.Worker);
        using var first = await AddAsync(owner, env.Product.Id, 2);
        using var second = await AddAsync(other, env.Product.Id, 1);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        using var disabled = await staff.PostAsync($"/api/clients/{env.Customer.Id}/disable", null);
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        Assert.Equal(2, (await env.StoredLinesAsync()).Count);
        using var denied = await owner.GetAsync("/api/cart");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        using var deletion = await staff.DeleteAsync($"/api/clients/{env.Customer.Id}");
        using var restoration = await staff.PostAsync($"/api/clients/{env.Customer.Id}/restore", null);
        Assert.Equal(HttpStatusCode.OK, deletion.StatusCode);
        Assert.Equal(HttpStatusCode.OK, restoration.StatusCode);
        Assert.Equal(env.OtherCustomer.Id, Assert.Single(await env.StoredLinesAsync()).ClientId);
    }

    internal static Task<HttpResponseMessage> AddAsync(HttpClient client, int productId, int quantity) =>
        client.PostAsJsonAsync("/api/cart/items", new { productId, quantity });

    internal sealed record Scenario(
        WebApplicationFactory<Program> Factory, User Customer, User OtherCustomer, User Worker, Product Product) : IAsyncDisposable
    {
        public static async Task<Scenario> StartAsync(Action<IWebHostBuilder>? configure = null)
        {
            var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Dumbo"] = Environment.GetEnvironmentVariable("DUMBO_TEST_DATABASE"),
                        ["Email:WorkerEnabled"] = "false"
                    }));
                configure?.Invoke(builder);
            });

            try
            {
                await using var scope = factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
                await db.Database.MigrateAsync();
                var customer = NewAccount(UserRole.Client);
                var other = NewAccount(UserRole.Client);
                var worker = NewAccount(UserRole.Worker);
                var product = new Product
                {
                    Sku = $"CART-{Guid.NewGuid():N}",
                    Name = "Pan integral",
                    Category = "Panadería",
                    Presentation = "500 g",
                    Price = 2490m,
                    Stock = 12
                };
                db.AddRange(customer, other, worker, product);
                await db.SaveChangesAsync();
                return new Scenario(factory, customer, other, worker, product);
            }
            catch
            {
                await factory.DisposeAsync();
                throw;
            }
        }

        public HttpClient CreateClient(User account)
        {
            using var scope = Factory.Services.CreateScope();
            var issuer = scope.ServiceProvider.GetRequiredService<IAccessTokenIssuer>();
            var token = issuer.Issue(account);
            var client = Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
            return client;
        }

        public async Task<List<CartItem>> StoredLinesAsync()
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
            return await db.CartItems.AsNoTracking().Where(item => item.ProductId == Product.Id).ToListAsync();
        }

        public ValueTask DisposeAsync() => Factory.DisposeAsync();

        internal static User NewAccount(UserRole role) => new()
        {
            Email = $"cart-{Guid.NewGuid():N}@example.test",
            FirstName = "Cart",
            LastName = "Customer",
            Phone = "+56912345678",
            Role = role,
            Status = UserStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
    }
}

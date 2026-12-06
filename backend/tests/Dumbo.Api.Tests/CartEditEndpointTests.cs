using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dumbo.Application.Carts;
using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

/// <summary>
/// Integration tests for editing and removing cart items, covering quantity replacement,
/// stock enforcement, strict payload validation, idempotent deletion, per-customer isolation,
/// session invalidation, and concurrent mutations against PostgreSQL.
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class CartEditEndpointTests
{
    private static Task<HttpResponseMessage> PutAsync(HttpClient client, int productId, object body) =>
        client.PutAsJsonAsync($"/api/cart/items/{productId}", body);

    [PostgresFact]
    public async Task Changing_the_quantity_replaces_it_and_respects_the_stock()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);
        using var added = await CartEndpointTests.AddAsync(client, env.Product.Id, 2);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        // Replaces (does not add): changes from 2 to 5 and recalculates the cart total.
        using var five = await PutAsync(client, env.Product.Id, new { quantity = 5 });
        Assert.Equal(HttpStatusCode.OK, five.StatusCode);
        Assert.True(five.Headers.CacheControl?.NoStore);
        var cart = (await five.Content.ReadFromJsonAsync<CartSummary>())!;
        Assert.Equal(5, Assert.Single(cart.Items).Quantity);
        Assert.Equal(12450m, cart.Total);
        Assert.Equal(5L, cart.ItemCount);

        // Exact stock boundary (12) is allowed.
        using var atLimit = await PutAsync(client, env.Product.Id, new { quantity = 12 });
        Assert.Equal(HttpStatusCode.OK, atLimit.StatusCode);

        // Exceeding stock (13 against stock 12): returns 409 with product and stock, keeping prior quantity.
        using var over = await PutAsync(client, env.Product.Id, new { quantity = 13 });
        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
        Assert.Equal("application/problem+json", over.Content.Headers.ContentType?.MediaType);
        var problem = await over.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("INSUFFICIENT_STOCK", problem.GetProperty("code").GetString());
        Assert.Equal("La cantidad seleccionada supera el stock disponible", problem.GetProperty("title").GetString());
        Assert.Equal(env.Product.Id, problem.GetProperty("productId").GetInt32());
        Assert.Equal(12, problem.GetProperty("availableStock").GetInt32());
        Assert.Equal(12, Assert.Single(await env.StoredLinesAsync()).Quantity);

        // Quantity can be decreased.
        using var one = await PutAsync(client, env.Product.Id, new { quantity = 1 });
        Assert.Equal(2490m, (await one.Content.ReadFromJsonAsync<CartSummary>())!.Total);

        // If stock drops after adding, increasing or keeping quantity above current stock returns 409.
        using var scope = env.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        await db.Set<Product>().Where(p => p.Id == env.Product.Id)
            .ExecuteUpdateAsync(change => change.SetProperty(p => p.Stock, 0));
        using var soldOut = await PutAsync(client, env.Product.Id, new { quantity = 1 });
        Assert.Equal(HttpStatusCode.Conflict, soldOut.StatusCode);
        Assert.Equal(0, (await soldOut.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("availableStock").GetInt32());
        Assert.Equal(1, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    [PostgresFact]
    public async Task Invalid_quantities_and_missing_lines_do_not_change_the_cart()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);

        // Non-existent line: returns 404 without creating a line (PUT does not insert).
        using var missing = await PutAsync(client, env.Product.Id, new { quantity = 1 });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("CART_ITEM_NOT_FOUND",
            (await missing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Empty(await env.StoredLinesAsync());

        using var added = await CartEndpointTests.AddAsync(client, env.Product.Id, 2);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        foreach (var quantity in new[] { "null", "0", "-1", "1.5", "2147483648", "\"2\"" })
        {
            using var body = new StringContent($$"""{"quantity":{{quantity}}}""", Encoding.UTF8, "application/json");
            using var invalid = await client.PutAsync($"/api/cart/items/{env.Product.Id}", body);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using var empty = new StringContent("{}", Encoding.UTF8, "application/json");
        using var withoutQuantity = await client.PutAsync($"/api/cart/items/{env.Product.Id}", empty);
        Assert.Equal(HttpStatusCode.BadRequest, withoutQuantity.StatusCode);
        Assert.True((await withoutQuantity.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("errors").TryGetProperty("quantity", out _));

        using var badProduct = await PutAsync(client, 0, new { quantity = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, badProduct.StatusCode);

        // None of the invalid requests modified the stored line.
        Assert.Equal(2, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    [PostgresFact]
    public async Task Removing_a_line_twice_does_not_fail_and_unknown_products_are_ignored()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);
        using var added = await CartEndpointTests.AddAsync(client, env.Product.Id, 2);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        using var first = await client.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        using var second = await client.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True(second.Headers.CacheControl?.NoStore);
        foreach (var response in new[] { first, second })
        {
            var cart = (await response.Content.ReadFromJsonAsync<CartSummary>())!;
            Assert.Empty(cart.Items);
            Assert.Equal(0L, cart.ItemCount);
            Assert.Equal(0m, cart.Total);
        }
        Assert.Empty(await env.StoredLinesAsync());

        // A non-existent product ID also succeeds without error ("not in my cart" is identical).
        using var unknown = await client.DeleteAsync($"/api/cart/items/{int.MaxValue}");
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);

        // Invalid route identifiers return 400: zero, negative, or non-numeric.
        foreach (var id in new[] { "0", "-3", "abc" })
        {
            using var invalid = await client.DeleteAsync($"/api/cart/items/{id}");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Each_customer_can_only_edit_their_own_cart()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var owner = env.CreateClient(env.Customer);
        using var other = env.CreateClient(env.OtherCustomer);
        using var staff = env.CreateClient(env.Worker);
        using var anonymous = env.Factory.CreateClient();
        using var added = await CartEndpointTests.AddAsync(owner, env.Product.Id, 4);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        // Another customer does not have this line: it appears missing (404), even if owner's ID is sent.
        using var edit = await PutAsync(other, env.Product.Id, new { quantity = 1, clientId = env.Customer.Id });
        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);

        // Deleting "their" line is a no-op for the other customer: 200 with their empty cart; owner's line stays.
        using var remove = await other.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        Assert.Empty((await remove.Content.ReadFromJsonAsync<CartSummary>())!.Items);
        var stored = Assert.Single(await env.StoredLinesAsync());
        Assert.Equal(env.Customer.Id, stored.ClientId);
        Assert.Equal(4, stored.Quantity);

        // Staff gets 403; unauthenticated callers get 401.
        using var staffPut = await PutAsync(staff, env.Product.Id, new { quantity = 1 });
        using var staffDelete = await staff.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        using var anonymousPut = await PutAsync(anonymous, env.Product.Id, new { quantity = 1 });
        using var anonymousDelete = await anonymous.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, staffPut.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, staffDelete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousPut.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousDelete.StatusCode);
        Assert.Equal(4, Assert.Single(await env.StoredLinesAsync()).Quantity);

        // A disabled account loses cart editing access as well
        using var disabled = await staff.PostAsync($"/api/clients/{env.Customer.Id}/disable", null);
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        using var deniedPut = await PutAsync(owner, env.Product.Id, new { quantity = 1 });
        using var deniedDelete = await owner.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedPut.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deniedDelete.StatusCode);
        Assert.Equal(4, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    [PostgresFact]
    public async Task Concurrent_edits_never_leave_a_quantity_above_the_stock()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var client = env.CreateClient(env.Customer);
        using var added = await CartEndpointTests.AddAsync(client, env.Product.Id, 1);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        // Concurrent updates: 13 and 14 exceed stock (12) and are rejected; 3 and 8 fit within stock.
        var responses = await Task.WhenAll(
            PutAsync(client, env.Product.Id, new { quantity = 13 }),
            PutAsync(client, env.Product.Id, new { quantity = 3 }),
            PutAsync(client, env.Product.Id, new { quantity = 14 }),
            PutAsync(client, env.Product.Id, new { quantity = 8 }));
        foreach (var response in responses)
            response.Dispose();

        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var line = Assert.Single(await env.StoredLinesAsync());
        // Last applied valid write; never 13 or 14
        Assert.Contains(line.Quantity, new[] { 3, 8 });   

        // Simultaneous edit and delete: no server error and cart ends in a consistent state.
        var mixed = await Task.WhenAll(
            PutAsync(client, env.Product.Id, new { quantity = 5 }),
            client.DeleteAsync($"/api/cart/items/{env.Product.Id}"));
        foreach (var response in mixed)
        {
            response.Dispose();
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound);
        }
        var remaining = await env.StoredLinesAsync();
        Assert.True(remaining.Count == 0 || remaining.Single().Quantity == 5);
    }
}
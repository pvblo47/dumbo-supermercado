using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Application.Carts;
using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class CheckoutReservationTests
{
    private const string OrderPath = "/api/checkout/orders";

    [PostgresFact]
    public async Task Reservation_keeps_physical_stock_and_is_reused_without_extending_it()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var customer = env.CreateClient(env.Customer);
        using var staff = env.CreateClient(env.Worker);
        using var anonymous = env.Factory.CreateClient();
        using var added = await CartEndpointTests.AddAsync(customer, env.Product.Id, 3);
        added.EnsureSuccessStatusCode();
        var total = env.Product.Price * 3;

        using var unauthorized = await ReserveAsync(anonymous, total);
        using var forbidden = await ReserveAsync(staff, total);
        using var incorrectTotal = await ReserveAsync(customer, total + 1);
        using var fractional = await ReserveAsync(customer, total + 0.5m);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        await AssertProblemAsync(incorrectTotal, HttpStatusCode.Conflict, "TOTAL_CHANGED");
        await AssertProblemAsync(fractional, HttpStatusCode.BadRequest, "INVALID_PAYMENT_AMOUNT");

        using var first = await ReserveAsync(customer, total);
        using var retry = await ReserveAsync(customer, total);
        var reservation = await ReadReservationAsync(first);
        Assert.Equal(reservation, await ReadReservationAsync(retry));
        Assert.Equal(total, reservation.Total);
        Assert.Equal("CLP", reservation.Currency);

        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var order = await db.PurchaseOrders.Include(order => order.Lines)
            .SingleAsync(order => order.ClientId == env.Customer.Id);
        Assert.Equal(TimeSpan.FromMinutes(15), order.ReservedUntil - order.CreatedAt);
        var line = Assert.Single(order.Lines);
        Assert.Equal(env.Product.Id, line.ProductId);
        Assert.Equal(env.Product.Sku, line.Sku);
        Assert.Equal(env.Product.Name, line.Name);
        Assert.Equal(env.Product.Price, line.UnitPrice);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(3, Assert.Single(await env.StoredLinesAsync()).Quantity);
        Assert.Equal(12, await db.Set<Product>().Where(product => product.Id == env.Product.Id)
            .Select(product => product.Stock).SingleAsync());
    }

    [PostgresFact]
    public async Task Concurrent_customers_cannot_reserve_the_same_stock_and_expiration_unlocks_the_cart()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var customer = env.CreateClient(env.Customer);
        using var other = env.CreateClient(env.OtherCustomer);
        using var staff = env.CreateClient(env.Worker);
        using var firstCart = await CartEndpointTests.AddAsync(customer, env.Product.Id, 7);
        using var secondCart = await CartEndpointTests.AddAsync(other, env.Product.Id, 7);
        firstCart.EnsureSuccessStatusCode();
        secondCart.EnsureSuccessStatusCode();

        var responses = await Task.WhenAll(ReserveAsync(customer, env.Product.Price * 7),
            ReserveAsync(other, env.Product.Price * 7));
        using var first = responses[0];
        using var second = responses[1];
        var reservation = await ReadReservationAsync(Assert.Single(responses, response => response.IsSuccessStatusCode));
        await AssertProblemAsync(Assert.Single(responses, response => !response.IsSuccessStatusCode),
            HttpStatusCode.Conflict, "INSUFFICIENT_STOCK");
        var (winner, winnerId, loser) = first.IsSuccessStatusCode
            ? (customer, env.Customer.Id, other)
            : (other, env.OtherCustomer.Id, customer);

        using var add = await CartEndpointTests.AddAsync(winner, env.Product.Id, 1);
        using var update = await winner.PutAsJsonAsync($"/api/cart/items/{env.Product.Id}", new { quantity = 1 });
        using var remove = await winner.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        using var deletion = await staff.DeleteAsync($"/api/clients/{winnerId}");
        await AssertProblemAsync(add, HttpStatusCode.Conflict, "CART_LOCKED");
        await AssertProblemAsync(update, HttpStatusCode.Conflict, "CART_LOCKED");
        await AssertProblemAsync(remove, HttpStatusCode.Conflict, "CART_LOCKED");
        await AssertProblemAsync(deletion, HttpStatusCode.Conflict, "PURCHASE_IN_PROGRESS");

        var review = await loser.GetFromJsonAsync<CheckoutReview>("/api/checkout/review");
        Assert.NotNull(review);
        Assert.False(review.CanProceed);
        Assert.Equal(5, Assert.Single(review.Cart.Items).AvailableStock);

        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var expiredAt = DateTime.UtcNow.AddMinutes(-1);
        await db.PurchaseOrders.Where(order => order.Id == reservation.OrderId).ExecuteUpdateAsync(setters => setters
            .SetProperty(order => order.CreatedAt, expiredAt.AddMinutes(-15))
            .SetProperty(order => order.ReservedUntil, expiredAt));

        using var released = await winner.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        released.EnsureSuccessStatusCode();
        using var next = await ReserveAsync(loser, env.Product.Price * 7);
        Assert.NotEqual(reservation.OrderId, (await ReadReservationAsync(next)).OrderId);
    }

    private static Task<HttpResponseMessage> ReserveAsync(HttpClient client, decimal confirmedTotal) =>
        client.PostAsJsonAsync(OrderPath, new { confirmedTotal });

    private static async Task<CheckoutReservation> ReadReservationAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CheckoutReservation>())!;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, body.GetProperty("code").GetString());
    }
}

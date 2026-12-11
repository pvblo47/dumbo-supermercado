using System.Net;
using System.Net.Http.Json;
using Dumbo.Application.Carts;
using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class CheckoutReviewTests
{
    private const string ReviewPath = "/api/checkout/review";

    [PostgresFact]
    public async Task Only_authenticated_customers_can_review_their_own_cart()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var anonymous = env.Factory.CreateClient();
        using var staff = env.CreateClient(env.Worker);
        using var customer = env.CreateClient(env.Customer);
        using var otherCustomer = env.CreateClient(env.OtherCustomer);
        using var added = await CartEndpointTests.AddAsync(otherCustomer, env.Product.Id, 1);
        added.EnsureSuccessStatusCode();

        using var unauthorized = await anonymous.GetAsync(ReviewPath);
        using var forbidden = await staff.GetAsync(ReviewPath);
        using var emptyResponse = await customer.GetAsync(ReviewPath);
        emptyResponse.EnsureSuccessStatusCode();
        var empty = (await emptyResponse.Content.ReadFromJsonAsync<CheckoutReview>())!;

        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.True(emptyResponse.Headers.CacheControl?.NoStore);
        Assert.False(empty.CanProceed);
        Assert.Equal("CART_EMPTY", empty.Issue?.Code);
        Assert.Empty(empty.Cart.Items);
        Assert.Equal(env.OtherCustomer.Id, Assert.Single(await env.StoredLinesAsync()).ClientId);
    }

    [PostgresFact]
    public async Task Review_uses_the_current_price_and_stock_without_reserving_or_consuming_either()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var customer = env.CreateClient(env.Customer);
        using var added = await CartEndpointTests.AddAsync(customer, env.Product.Id, 3);
        added.EnsureSuccessStatusCode();

        await UpdateProductAsync(env, 1990.50m, 5);
        var review = await customer.GetFromJsonAsync<CheckoutReview>(ReviewPath);

        Assert.NotNull(review);
        Assert.True(review.CanProceed);
        Assert.Null(review.Issue);
        Assert.Equal("CLP", review.Cart.Currency);
        Assert.Equal(5971.50m, review.Cart.Total);
        Assert.Equal(5, Assert.Single(review.Cart.Items).AvailableStock);

        var repeated = await customer.GetFromJsonAsync<CheckoutReview>(ReviewPath);
        Assert.Equal(5, Assert.Single(repeated!.Cart.Items).AvailableStock);
        Assert.Equal(3, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    [PostgresFact]
    public async Task Reduced_stock_blocks_the_review_and_preserves_the_cart()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var customer = env.CreateClient(env.Customer);
        using var added = await CartEndpointTests.AddAsync(customer, env.Product.Id, 3);
        added.EnsureSuccessStatusCode();

        await UpdateProductAsync(env, 2490m, 1);
        var review = await customer.GetFromJsonAsync<CheckoutReview>(ReviewPath);

        Assert.NotNull(review);
        Assert.False(review.CanProceed);
        Assert.Equal("INSUFFICIENT_STOCK", review.Issue?.Code);
        Assert.Equal("Uno o más productos en el carrito no cuentan con stock suficiente para completar la compra",
            review.Issue?.Message);
        var line = Assert.Single(review.Cart.Items);
        Assert.Equal(1, line.AvailableStock);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(3, Assert.Single(await env.StoredLinesAsync()).Quantity);
    }

    private static async Task UpdateProductAsync(CartEndpointTests.Scenario env, decimal price, int stock)
    {
        await using var scope = env.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        await db.Set<Product>()
            .Where(product => product.Id == env.Product.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(product => product.Price, price)
                .SetProperty(product => product.Stock, stock));
    }
}

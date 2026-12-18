using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Application.Carts;
using Dumbo.Infrastructure.Payments;
using Dumbo.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class WebpayClientTests
{
    [Theory]
    [InlineData(-2, true, null, null, true)]
    [InlineData(-2, false, null, null, true)]
    [InlineData(null, false, null, null, true)]
    [InlineData(null, true, null, null, false)]
    [InlineData(-2, true, "AUTH01", null, false)]
    [InlineData(-2, true, null, "VD", false)]
    [InlineData(0, true, null, null, false)]
    [InlineData(-1, true, null, null, false)]
    public void Initialized_status_distinguishes_a_rejected_attempt_from_uncertainty(
        int? code, bool card, string? authorization, string? paymentType, bool expected)
    {
        var result = new WebpayResult("order", "session", 7470, "INITIALIZED", code, authorization,
            card ? JsonSerializer.SerializeToElement(new { card_number = "6623" }) : null, paymentType);
        Assert.Equal(expected, result.IsInitializedWithoutAuthorization);
        Assert.False(result.IsApprovedFor("order", "session", 7470));
    }

    [PostgresFact]
    public async Task Starting_a_reserved_order_twice_reuses_the_provider_token()
    {
        await using var env = await CartEndpointTests.Scenario.StartAsync();
        using var customer = env.CreateClient(env.Customer);
        using var added = await CartEndpointTests.AddAsync(customer, env.Product.Id, 3);
        added.EnsureSuccessStatusCode();
        using var response = await customer.PostAsJsonAsync("/api/checkout/orders", new { confirmedTotal = 7470 });
        response.EnsureSuccessStatusCode();
        var order = (await response.Content.ReadFromJsonAsync<CheckoutReservation>())!;
        var handler = new StubHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://webpay3gint.transbank.cl/") };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Webpay:EnableStart"] = "true",
            ["Webpay:CommerceCode"] = "test-commerce",
            ["Webpay:ApiKey"] = "test-key",
            ["Webpay:ReturnUrl"] = "https://dumbo.example/api/webpay/return"
        }).Build();

        async Task<WebpayOrderStartResult> StartAsync()
        {
            await using var scope = env.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
            var start = new WebpayOrderStart(db, new WebpayClient(http), configuration, TimeProvider.System);
            return await start.ExecuteAsync(env.Customer.Id, env.Customer.SessionVersion, order.OrderId, CancellationToken.None);
        }

        var first = await StartAsync();
        Assert.Equal(WebpayStartOutcome.Ready, first.Outcome);
        Assert.Equal(first, await StartAsync());
        Assert.Equal(HttpMethod.Post, Assert.Single(handler.Methods));
        using var remove = await customer.DeleteAsync($"/api/cart/items/{env.Product.Id}");
        Assert.Equal(HttpStatusCode.Conflict, remove.StatusCode);
    }

    [Fact]
    public async Task Sends_the_order_and_verifies_the_confirmation_against_the_expected_purchase()
    {
        var handler = new StubHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://webpay3gint.transbank.cl/") };
        var webpay = new WebpayClient(http);

        var payment = await webpay.StartAsync("pedido-1", "sesion-1", 7470,
            new Uri("https://dumbo.example/api/webpay/return"), CancellationToken.None);
        Assert.Equal("abc", payment.Token);
        Assert.Equal(7470, handler.StartRequest.GetProperty("amount").GetInt32());
        Assert.Equal("pedido-1", handler.StartRequest.GetProperty("buy_order").GetString());
        Assert.Equal("sesion-1", handler.StartRequest.GetProperty("session_id").GetString());

        var result = await webpay.ConfirmAsync(payment.Token, CancellationToken.None);
        Assert.True(result.IsApprovedFor("pedido-1", "sesion-1", 7470));
        Assert.False(result.IsApprovedFor("pedido-2", "sesion-1", 7470));
        Assert.False(result.IsApprovedFor("pedido-1", "sesion-1", 1));
        Assert.Equal(result, await webpay.GetStatusAsync(payment.Token, CancellationToken.None));
        Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Get }, handler.Methods);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public JsonElement StartRequest { get; private set; }
        public List<HttpMethod> Methods { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Methods.Add(request.Method);
            Assert.Equal("application/json", request.Content?.Headers.ContentType?.MediaType);
            const string path = "/rswebpaytransaction/api/webpay/v1.2/transactions";
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal(path, request.RequestUri!.AbsolutePath);
                StartRequest = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { token = "abc", url = "https://webpay3gint.transbank.cl/webpayserver/initTransaction" })
                };
            }

            Assert.Equal(path + "/abc", request.RequestUri!.AbsolutePath);
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    buy_order = "pedido-1", session_id = "sesion-1", amount = 7470, status = "AUTHORIZED", response_code = 0
                })
            };
        }
    }
}

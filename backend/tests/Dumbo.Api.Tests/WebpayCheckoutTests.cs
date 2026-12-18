using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Api.Workers;
using Dumbo.Application.Carts;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Payments;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class WebpayCheckoutTests
{
    [PostgresFact]
    public async Task Returning_to_webpay_reuses_the_same_token_until_the_link_expires()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        var startedAt = checkout.Clock.Now;
        var path = $"/api/checkout/orders/{orderId}/webpay";
        checkout.Clock.Now = startedAt.AddMinutes(4).AddSeconds(59);

        var order = await checkout.ReadOrderAsync(orderId);
        Assert.Equal(startedAt.AddMinutes(10).UtcDateTime, order.WebpayPaymentUntil);
        Assert.Equal(startedAt.AddMinutes(5).UtcDateTime, order.WebpayResumeUntil);
        Assert.Equal(checkout.Clock.Now.UtcDateTime, order.ServerTime);
        Assert.Equal(order.WebpayPaymentUntil, await checkout.NextCheckAsync(orderId));
        using var resumed = await checkout.Customer.PostAsync(path, null);
        resumed.EnsureSuccessStatusCode();
        Assert.Equal(token, (await resumed.Content.ReadFromJsonAsync<WebpayStart>())?.Token);

        checkout.Clock.Now = startedAt.AddMinutes(5);
        using var expired = await checkout.Customer.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        Assert.Equal(1, checkout.Bank.StartCalls);
    }

    [PostgresFact]
    public async Task Cancelling_an_unstarted_order_releases_only_the_owners_reservation()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var orderId = await checkout.ReserveAsync();
        var path = $"/api/checkout/orders/{orderId}/cancel";
        using var other = checkout.Env.CreateClient(checkout.Env.OtherCustomer);
        using var forbidden = await other.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);

        using var cancelled = await checkout.Customer.PostAsync(path, null);
        cancelled.EnsureSuccessStatusCode();
        Assert.Equal("Cancelled", (await cancelled.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        using var repeated = await checkout.Customer.PostAsync(path, null);
        Assert.Equal("Cancelled", (await repeated.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        using var restart = await checkout.Customer.PostAsync($"/api/checkout/orders/{orderId}/webpay", null);
        Assert.Equal(HttpStatusCode.Conflict, restart.StatusCode);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(3, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, checkout.Bank.StartCalls);
    }

    [PostgresFact]
    public async Task A_customer_can_cancel_an_open_webpay_attempt_that_has_no_authorization()
    {
        await using var checkout = await TestCheckout.StartAsync();
        using var staff = checkout.Env.CreateClient(checkout.Env.Worker);
        var (orderId, token) = await checkout.StartPaymentAsync(TimeSpan.FromMinutes(14));
        checkout.Bank.Status = "INITIALIZED";
        var path = $"/api/checkout/orders/{orderId}";

        using var cancelled = await checkout.Customer.PostAsync($"{path}/cancel", null);
        cancelled.EnsureSuccessStatusCode();
        Assert.Equal("Cancelled", (await cancelled.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(3, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));

        using var resumed = await checkout.Customer.PostAsync($"{path}/webpay", null);
        Assert.Equal(HttpStatusCode.Conflict, resumed.StatusCode);
        using var edited = await checkout.Customer.PutAsJsonAsync($"/api/cart/items/{checkout.Env.Product.Id}", new { quantity = 2 });
        edited.EnsureSuccessStatusCode();
        using var deletion = await staff.DeleteAsync($"/api/clients/{checkout.Env.Customer.Id}");
        Assert.Equal(HttpStatusCode.Conflict, deletion.StatusCode);
        using var next = await checkout.Customer.PostAsJsonAsync("/api/checkout/orders", new { confirmedTotal = 4980 });
        next.EnsureSuccessStatusCode();
        var nextOrder = (await next.Content.ReadFromJsonAsync<CheckoutReservation>())!;
        Assert.NotEqual(orderId, nextOrder.OrderId);

        checkout.Clock.Now = checkout.Clock.Now.AddMinutes(1);
        await checkout.CheckDueAsync();
        Assert.Equal("Cancelled", (await checkout.ReadOrderAsync(orderId)).Status);

        checkout.Bank.Status = "AUTHORIZED";
        checkout.Clock.Now = checkout.Clock.Now.AddMinutes(4);
        await checkout.CheckDueAsync();
        Assert.Equal("Paid", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(9, await checkout.StockAsync());
        Assert.Equal(2, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(nextOrder.OrderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
        Assert.Equal(0, checkout.Bank.ConfirmCalls);

        using var callback = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, callback.StatusCode);
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
    }

    [PostgresFact]
    public async Task A_cancellation_retry_waits_for_a_response_code_when_webpay_shows_card_data()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, _) = await checkout.StartPaymentAsync();
        checkout.Bank.Unavailable = true;
        checkout.Bank.Status = "INITIALIZED";
        var path = $"/api/checkout/orders/{orderId}/cancel";

        using var unknown = await checkout.Customer.PostAsync(path, null);
        Assert.Equal("CancellationRequested", (await unknown.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);

        checkout.Bank.Unavailable = false;
        checkout.Bank.HasCardData = true;
        using var checking = await checkout.Customer.PostAsync(path, null);
        Assert.Equal("CancellationRequested", (await checking.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);

        checkout.Bank.ResponseCodeOverride = -2;
        using var retry = await checkout.Customer.PostAsync(path, null);
        Assert.Equal("Cancelled", (await retry.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
    }

    [PostgresFact]
    public async Task Concurrent_checks_release_a_pending_cancellation_after_rejection_with_card_data()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, _) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "INITIALIZED";
        checkout.Bank.HasCardData = true;
        using var pending = await checkout.Customer.PostAsync($"/api/checkout/orders/{orderId}/cancel", null);
        Assert.Equal("CancellationRequested", (await pending.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);

        checkout.Bank.ResponseCodeOverride = -2;
        checkout.Clock.Now = (await checkout.NextCheckAsync(orderId))!.Value.AddSeconds(1);
        await Task.WhenAll(checkout.CheckDueAsync(), checkout.CheckDueAsync());
        Assert.Equal("Cancelled", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));
        using var edit = await checkout.Customer.PutAsJsonAsync($"/api/cart/items/{checkout.Env.Product.Id}", new { quantity = 2 });
        edit.EnsureSuccessStatusCode();

        // Even a late authorization must be applied exactly once and preserve the edited cart.
        checkout.Bank.Status = "AUTHORIZED";
        checkout.Bank.ResponseCodeOverride = null;
        checkout.Clock.Now = (await checkout.NextCheckAsync(orderId))!.Value.AddSeconds(1);
        await Task.WhenAll(checkout.CheckDueAsync(), checkout.CheckDueAsync());
        await checkout.CheckDueAsync();
        Assert.Equal("Paid", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(9, await checkout.StockAsync());
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
        Assert.Equal(2, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
    }

    [PostgresFact]
    public async Task A_cancellation_request_blocks_resuming_and_waits_for_a_terminal_bank_result()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "INITIALIZED";
        checkout.Bank.AmountAdjustment = 1;
        var path = $"/api/checkout/orders/{orderId}";

        using var requested = await checkout.Customer.PostAsync($"{path}/cancel", null);
        requested.EnsureSuccessStatusCode();
        var pending = (await requested.Content.ReadFromJsonAsync<CheckoutOrderDetails>())!;
        Assert.Equal("CancellationRequested", pending.Status);
        Assert.False(pending.CanCancel);
        Assert.Null(pending.WebpayResumeUntil);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        using var resumed = await checkout.Customer.PostAsync($"{path}/webpay", null);
        Assert.Equal(HttpStatusCode.Conflict, resumed.StatusCode);

        using var callback = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, callback.StatusCode);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
        Assert.Equal("CancellationRequested", (await checkout.ReadOrderAsync(orderId)).Status);

        checkout.Bank.AmountAdjustment = 0;
        checkout.Bank.Status = "FAILED";
        checkout.Clock.Now = checkout.Clock.Now.AddMinutes(1);
        await checkout.CheckDueAsync();

        Assert.Equal("Cancelled", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(3, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);

        checkout.Bank.Status = "AUTHORIZED";
        using var late = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, late.StatusCode);
        Assert.Equal("Paid", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
        Assert.Equal(9, await checkout.StockAsync());
        Assert.Equal(3, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
    }

    [PostgresFact]
    public async Task The_return_is_idempotent_and_only_the_owner_can_read_the_receipt()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        var path = $"/api/webpay/return?orderId={orderId:D}&token_ws={token}";

        using var forged = await checkout.Browser.GetAsync($"/api/webpay/return?orderId={orderId:D}&token_ws=wrong-token");
        Assert.Equal("/compra/revision", forged.Headers.Location?.OriginalString);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
        var returns = await Task.WhenAll(checkout.Browser.GetAsync(path), checkout.Browser.GetAsync(path));
        foreach (var response in returns)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
                Assert.Equal($"/compra/confirmacion/{orderId:D}", response.Headers.Location?.OriginalString);
            }
        }

        var order = await checkout.ReadOrderAsync(orderId);
        Assert.Equal("Paid", order.Status);
        Assert.Equal(7470m, order.Total);
        Assert.Equal(3, Assert.Single(order.Lines).Quantity);
        Assert.Equal("TEST01", order.AuthorizationCode);
        Assert.Equal(1, checkout.Bank.ConfirmCalls);
        Assert.Equal(9, await checkout.StockAsync());
        Assert.Empty(await checkout.Env.StoredLinesAsync());
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
        using var cancelAfterApproval = await checkout.Customer.PostAsync($"/api/checkout/orders/{orderId}/cancel", null);
        Assert.Equal("Paid", (await cancelAfterApproval.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        using var other = checkout.Env.CreateClient(checkout.Env.OtherCustomer);
        using var privateOrder = await other.GetAsync($"/api/checkout/orders/{orderId}");
        Assert.Equal(HttpStatusCode.NotFound, privateOrder.StatusCode);
    }

    [PostgresFact]
    public async Task Webpay_abort_after_a_rejected_card_releases_the_cart_and_keeps_monitoring()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "INITIALIZED";
        checkout.Bank.HasCardData = true;
        checkout.Bank.ResponseCodeOverride = -2;
        var url = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("/api/webpay/return", checkout.Bank.AbortFields(token));
        using var response = await checkout.Browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Equal("Cancelled", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.NotNull(await checkout.NextCheckAsync(orderId));
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
    }

    [PostgresFact]
    public async Task The_complete_webpay_abort_return_unlocks_the_cart_when_the_attempt_is_still_initialized()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "INITIALIZED";
        var path = $"/api/checkout/orders/{orderId}";
        var returned = checkout.Bank.AbortFields(token);

        using var cancelled = await checkout.Browser.GetAsync(
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("/api/webpay/return", returned));
        Assert.Equal(HttpStatusCode.SeeOther, cancelled.StatusCode);
        Assert.Equal($"/compra/confirmacion/{orderId:D}?salida=webpay", cancelled.Headers.Location?.OriginalString);
        Assert.Equal("Cancelled", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(3, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
        Assert.Equal(1, checkout.Bank.StatusCalls);

        using var resume = await checkout.Customer.PostAsync($"{path}/webpay", null);
        Assert.Equal(HttpStatusCode.Conflict, resume.StatusCode);
        using var next = await checkout.Customer.PostAsJsonAsync("/api/checkout/orders", new { confirmedTotal = 7470 });
        next.EnsureSuccessStatusCode();
        Assert.NotEqual(orderId, (await next.Content.ReadFromJsonAsync<CheckoutReservation>())!.OrderId);
    }

    [PostgresFact]
    public async Task An_abort_is_verified_after_an_outage_and_ignores_mixed_or_incorrect_return_fields()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "INITIALIZED";
        var path = $"/api/webpay/return?orderId={orderId:D}";

        var incorrect = checkout.Bank.AbortFields(token);
        incorrect["TBK_ID_SESION"] = Guid.NewGuid().ToString("N");
        using var incorrectForm = new FormUrlEncodedContent(incorrect);
        using var rejected = await checkout.Browser.PostAsync(path, incorrectForm);
        Assert.Equal(HttpStatusCode.SeeOther, rejected.StatusCode);
        Assert.Equal("PendingVerification", (await checkout.ReadOrderAsync(orderId)).Status);

        var mixed = checkout.Bank.AbortFields(token);
        mixed["token_ws"] = token;
        using var mixedForm = new FormUrlEncodedContent(mixed);
        using var ambiguous = await checkout.Browser.PostAsync(path, mixedForm);
        Assert.Equal(HttpStatusCode.SeeOther, ambiguous.StatusCode);
        Assert.Equal("PendingVerification", (await checkout.ReadOrderAsync(orderId)).Status);

        checkout.Bank.Unavailable = true;
        using var abort = new FormUrlEncodedContent(checkout.Bank.AbortFields(token));
        using var reported = await checkout.Browser.PostAsync(path, abort);
        Assert.Equal(HttpStatusCode.SeeOther, reported.StatusCode);
        Assert.Equal("CancellationRequested", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);

        checkout.Bank.Unavailable = false;
        checkout.Clock.Now = checkout.Clock.Now.AddMinutes(1);
        await checkout.CheckDueAsync();
        Assert.Equal("Cancelled", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
    }

    [PostgresFact]
    public async Task An_aborted_return_uses_bank_status_and_unlocks_the_unchanged_cart_on_a_terminal_failure()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "INITIALIZED";
        using var firstForm = new FormUrlEncodedContent(new Dictionary<string, string> { ["TBK_TOKEN"] = token });
        using var pending = await checkout.Browser.PostAsync($"/api/webpay/return?orderId={orderId:D}", firstForm);
        Assert.Equal($"/compra/confirmacion/{orderId:D}?salida=webpay", pending.Headers.Location?.OriginalString);
        Assert.Equal("PendingVerification", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(orderId, (await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);

        checkout.Bank.Status = "FAILED";
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["TBK_TOKEN"] = token });
        using var response = await checkout.Browser.PostAsync($"/api/webpay/return?orderId={orderId:D}", form);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Equal($"/compra/confirmacion/{orderId:D}?salida=webpay", response.Headers.Location?.OriginalString);
        Assert.Equal("NotCompleted", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Null((await checkout.Customer.GetFromJsonAsync<CartSummary>("/api/cart"))?.ActiveOrderId);
        Assert.Equal(0, checkout.Bank.ConfirmCalls);
        Assert.Equal(2, checkout.Bank.StatusCalls);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(3, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));

        using var changed = await checkout.Customer.PutAsJsonAsync($"/api/cart/items/{checkout.Env.Product.Id}", new { quantity = 2 });
        changed.EnsureSuccessStatusCode();

        // If the provider later reports this same order as authorized, use current availability and preserve the newer cart.
        checkout.Bank.Status = "AUTHORIZED";
        using var late = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, late.StatusCode);
        Assert.Equal("Paid", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(9, await checkout.StockAsync());
        Assert.Equal(2, Assert.Single(await checkout.Env.StoredLinesAsync()).Quantity);
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
    }

    [PostgresFact]
    public async Task A_lost_confirmation_response_recovers_from_bank_status_without_a_second_commit()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Unavailable = true;

        using var callback = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, callback.StatusCode);
        var pending = await checkout.ReadOrderAsync(orderId);
        Assert.Equal("PendingVerification", pending.Status);
        Assert.False(pending.CanCancel);
        using var cancelDuringConfirmation = await checkout.Customer.PostAsync($"/api/checkout/orders/{orderId}/cancel", null);
        Assert.Equal("PendingVerification", (await cancelDuringConfirmation.Content.ReadFromJsonAsync<CheckoutOrderDetails>())?.Status);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));

        checkout.Bank.Unavailable = false;
        checkout.Clock.Now = checkout.Clock.Now.AddMinutes(1);
        await checkout.CheckDueAsync();
        Assert.Equal("Paid", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(1, checkout.Bank.ConfirmCalls);
        Assert.Equal(1, await checkout.ReceiptsAsync(orderId));
    }

    [PostgresFact]
    public async Task A_mismatched_amount_stays_locked_and_is_rechecked_then_escalated_to_admin()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.AmountAdjustment = 1;
        using var admin = await checkout.CreateAdminAsync();
        using var callback = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, callback.StatusCode);

        var firstUncertainty = checkout.Clock.Now;
        Assert.Equal("PendingVerification", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(firstUncertainty.AddMinutes(1).UtcDateTime, await checkout.NextCheckAsync(orderId));
        foreach (var (minute, nextMinute) in new[] { (1, 5), (5, 15), (15, 30) })
        {
            checkout.Clock.Now = firstUncertainty.AddMinutes(minute);
            await checkout.CheckDueAsync();
            Assert.Equal(firstUncertainty.AddMinutes(nextMinute).UtcDateTime, await checkout.NextCheckAsync(orderId));
        }
        checkout.Clock.Now = firstUncertainty.AddHours(24);
        await checkout.CheckDueAsync();
        Assert.Null(await checkout.NextCheckAsync(orderId));
        Assert.Equal("ReviewRequired", (await checkout.ReadOrderAsync(orderId)).Status);
        using var blocked = await checkout.Customer.DeleteAsync($"/api/cart/items/{checkout.Env.Product.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));
        using var unauthorized = await checkout.Customer.GetAsync("/api/admin/payments/incidents");
        Assert.Equal(HttpStatusCode.Forbidden, unauthorized.StatusCode);
        var incidents = await admin.GetFromJsonAsync<WebpayIncident[]>("/api/admin/payments/incidents");
        Assert.Contains(incidents!, incident => incident.OrderId == orderId && incident.CanConsultWebpay);

        checkout.Bank.AmountAdjustment = 0;
        using var reconciled = await admin.PostAsync($"/api/admin/payments/incidents/{orderId}/review", null);
        reconciled.EnsureSuccessStatusCode();
        Assert.Equal("Paid", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(1, checkout.Bank.ConfirmCalls);
    }

    [PostgresFact]
    public async Task A_late_approval_cannot_consume_another_orders_hold_and_the_bank_refund_closes_the_incident()
    {
        await using var checkout = await TestCheckout.StartAsync();
        var (orderId, token) = await checkout.StartPaymentAsync();
        checkout.Bank.Status = "FAILED";
        using var rejected = await checkout.Browser.GetAsync($"/api/webpay/return?orderId={orderId:D}");
        Assert.Equal(HttpStatusCode.SeeOther, rejected.StatusCode);

        using var other = checkout.Env.CreateClient(checkout.Env.OtherCustomer);
        using var added = await CartEndpointTests.AddAsync(other, checkout.Env.Product.Id, 10);
        added.EnsureSuccessStatusCode();
        using var held = await other.PostAsJsonAsync("/api/checkout/orders", new { confirmedTotal = 24900 });
        held.EnsureSuccessStatusCode();

        checkout.Bank.Status = "AUTHORIZED";
        using var late = await checkout.Browser.GetAsync($"/api/webpay/return?token_ws={token}");
        Assert.Equal(HttpStatusCode.SeeOther, late.StatusCode);
        Assert.Equal("StockIncident", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(12, await checkout.StockAsync());
        Assert.Equal(0, await checkout.ReceiptsAsync(orderId));
        using var staff = checkout.Env.CreateClient(checkout.Env.Worker);
        using var blockedDeletion = await staff.DeleteAsync($"/api/clients/{checkout.Env.Customer.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blockedDeletion.StatusCode);

        checkout.Bank.Status = "REVERSED";
        using var admin = await checkout.CreateAdminAsync();
        using var reviewed = await admin.PostAsync($"/api/admin/payments/incidents/{orderId}/review", null);
        reviewed.EnsureSuccessStatusCode();
        Assert.Equal("Refunded", (await checkout.ReadOrderAsync(orderId)).Status);
        Assert.Equal(12, await checkout.StockAsync());
    }

    private sealed class TestCheckout : IAsyncDisposable
    {
        public CartEndpointTests.Scenario Env { get; }
        public StubBank Bank { get; }
        public MutableClock Clock { get; }
        public HttpClient Customer { get; }
        public HttpClient Browser { get; }

        private TestCheckout(CartEndpointTests.Scenario env, StubBank bank, MutableClock clock)
        {
            Env = env;
            Bank = bank;
            Clock = clock;
            Customer = env.CreateClient(env.Customer);
            Browser = env.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        }

        public static async Task<TestCheckout> StartAsync()
        {
            var clock = new MutableClock(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            var bank = new StubBank();
            var env = await CartEndpointTests.Scenario.StartAsync(builder =>
            {
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Webpay:EnableStart"] = "true",
                        ["Webpay:CommerceCode"] = "local-test",
                        ["Webpay:ApiKey"] = "local-test",
                        ["Webpay:ReturnUrl"] = "https://dumbo.example/api/webpay/return"
                    }));
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<TimeProvider>();
                    services.RemoveAll<WebpayClient>();
                    var worker = services.Single(descriptor => descriptor.ServiceType == typeof(IHostedService) &&
                        descriptor.ImplementationType == typeof(WebpayReconciliationWorker));
                    services.Remove(worker);
                    services.AddSingleton<TimeProvider>(clock);
                    services.AddSingleton(_ => new HttpClient(bank) { BaseAddress = new Uri("https://webpay3gint.transbank.cl/") });
                    services.AddScoped<WebpayClient>();
                });
            });
            return new TestCheckout(env, bank, clock);
        }

        public async Task<Guid> ReserveAsync()
        {
            using var added = await CartEndpointTests.AddAsync(Customer, Env.Product.Id, 3);
            added.EnsureSuccessStatusCode();
            using var reserved = await Customer.PostAsJsonAsync("/api/checkout/orders", new { confirmedTotal = 7470 });
            reserved.EnsureSuccessStatusCode();
            return (await reserved.Content.ReadFromJsonAsync<CheckoutReservation>())!.OrderId;
        }

        public async Task<(Guid Id, string Token)> StartPaymentAsync(TimeSpan afterReservation = default)
        {
            var orderId = await ReserveAsync();
            Clock.Now = Clock.Now.Add(afterReservation);
            using var start = await Customer.PostAsync($"/api/checkout/orders/{orderId}/webpay", null);
            start.EnsureSuccessStatusCode();
            var payment = (await start.Content.ReadFromJsonAsync<WebpayStart>())!;
            Assert.Contains($"orderId={orderId:D}", Bank.ReturnUrl);
            return (orderId, payment.Token);
        }

        public async Task<CheckoutOrderDetails> ReadOrderAsync(Guid orderId) =>
            (await Customer.GetFromJsonAsync<CheckoutOrderDetails>($"/api/checkout/orders/{orderId}"))!;

        public Task<int> StockAsync() => InDatabaseAsync(db => db.Set<Product>().Where(product => product.Id == Env.Product.Id)
            .Select(product => product.Stock).SingleAsync());

        public Task<int> ReceiptsAsync(Guid orderId) => InDatabaseAsync(db =>
            db.EmailOutbox.CountAsync(email => email.PurchaseOrderId == orderId && email.Kind == EmailOutboxKind.PurchaseReceipt));

        public Task<DateTime?> NextCheckAsync(Guid orderId) => InDatabaseAsync(db => db.PurchaseOrders.Where(order => order.Id == orderId)
            .Select(order => order.NextPaymentCheckAt).SingleAsync());

        public async Task CheckDueAsync()
        {
            await using var scope = Env.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<WebpayOrderResults>().CheckDueAsync(100, CancellationToken.None);
        }

        public Task<HttpClient> CreateAdminAsync() => InDatabaseAsync(async db =>
        {
            var user = new User
            {
                Email = $"admin-{Guid.NewGuid():N}@example.test", FirstName = "Admin", LastName = "Webpay",
                Phone = "+56912345678", Role = UserRole.Admin, Status = UserStatus.Active, CreatedAt = DateTime.UtcNow
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return Env.CreateClient(user);
        });

        private async Task<T> InDatabaseAsync<T>(Func<DumboDbContext, Task<T>> action)
        {
            await using var scope = Env.Factory.Services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<DumboDbContext>());
        }

        public async ValueTask DisposeAsync()
        {
            Customer.Dispose();
            Browser.Dispose();
            await Env.DisposeAsync();
        }
    }

    private sealed class StubBank : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, BankOrder> orders = new();
        public int StartCalls => orders.Count;
        private int confirmCalls;
        private int statusCalls;
        public int ConfirmCalls => confirmCalls;
        public int StatusCalls => statusCalls;
        public string Status { get; set; } = "AUTHORIZED";
        public decimal AmountAdjustment { get; set; }
        public bool Unavailable { get; set; }
        public bool HasCardData { get; set; }
        public int? ResponseCodeOverride { get; set; }
        public string ReturnUrl { get; private set; } = "";

        public Dictionary<string, string?> AbortFields(string token)
        {
            var order = orders[token];
            return new()
            {
                ["TBK_TOKEN"] = token,
                ["TBK_ORDEN_COMPRA"] = order.BuyOrder,
                ["TBK_ID_SESION"] = order.SessionId
            };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                ReturnUrl = body.GetProperty("return_url").GetString()!;
                var token = Guid.NewGuid().ToString("N");
                orders[token] = new BankOrder(body.GetProperty("buy_order").GetString()!, body.GetProperty("session_id").GetString()!,
                    body.GetProperty("amount").GetDecimal());
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { token, url = "https://webpay3gint.transbank.cl/webpayserver/initTransaction" })
                };
            }

            if (request.Method == HttpMethod.Put)
                Interlocked.Increment(ref confirmCalls);
            else
                Interlocked.Increment(ref statusCalls);
            if (Unavailable)
                throw new HttpRequestException("Simulated network failure.");
            var transactionToken = request.RequestUri!.Segments.Last();
            if (!orders.TryGetValue(transactionToken, out var order))
                return new(HttpStatusCode.NotFound);

            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    buy_order = order.BuyOrder, session_id = order.SessionId, amount = order.Amount + AmountAdjustment,
                    status = Status,
                    response_code = ResponseCodeOverride ?? (Status switch { "FAILED" => (int?)-1, "INITIALIZED" => null, _ => 0 }),
                    authorization_code = Status == "AUTHORIZED" ? "TEST01" : null,
                    card_detail = Status == "AUTHORIZED" || HasCardData ? new { card_number = "6623" } : null
                })
            };
        }

        private sealed record BankOrder(string BuyOrder, string SessionId, decimal Amount);
    }
}

using System.Text.Json;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Payments;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Dumbo.Infrastructure.Persistence;

public enum WebpayStartOutcome { Ready, Disabled, Unauthorized, NotFound, Expired, Pending }

public sealed record WebpayOrderStartResult(WebpayStartOutcome Outcome, WebpayStart? Payment = null);

public sealed class WebpayOrderStart(DumboDbContext db, WebpayClient webpay, IConfiguration configuration, TimeProvider clock)
{
    public bool IsEnabled => TryGetReturnUrl(out _);

    public async Task<WebpayOrderStartResult> ExecuteAsync(Guid clientId, Guid sessionVersion, Guid orderId,
        CancellationToken cancellationToken)
    {
        if (!TryGetReturnUrl(out var returnUrl))
            return new(WebpayStartOutcome.Disabled);

        decimal total;
        DateTime checkAt;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (!await CartStore.LockActiveClientAsync(db, clientId, sessionVersion, cancellationToken))
                return new(WebpayStartOutcome.Unauthorized);

            var order = await db.PurchaseOrders.SingleOrDefaultAsync(candidate =>
                candidate.Id == orderId && candidate.ClientId == clientId, cancellationToken);
            if (order is null)
                return new(WebpayStartOutcome.NotFound);
            if (order.ReservationReleasedAt is not null)
                return new(WebpayStartOutcome.Expired);
            if (order.WebpayStartedAt is not null)
            {
                if (order.WebpayToken is { } token && order.WebpayUrl is { } url &&
                    ResumeUntil(order) > clock.GetUtcNow().UtcDateTime)
                    return new(WebpayStartOutcome.Ready, new WebpayStart(token, url));
                return new(WebpayStartOutcome.Pending);
            }

            var now = clock.GetUtcNow().UtcDateTime;
            if (order.ReservedUntil <= now)
                return new(WebpayStartOutcome.Expired);

            total = order.Total;
            order.WebpayStartedAt = now;
            var estimatedDeadline = now.Add(WebpayClient.EstimatedPaymentWindow);
            checkAt = estimatedDeadline < order.ReservedUntil ? estimatedDeadline : order.ReservedUntil;
            // A restart between the provider request and the token write still leaves a due check.
            order.NextPaymentCheckAt = now.AddMinutes(1);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        WebpayStart payment;
        try
        {
            var orderReturn = QueryHelpers.AddQueryString(returnUrl!.AbsoluteUri, "orderId", orderId.ToString("D"));
            payment = await webpay.StartAsync(WebpayOrderReference.BuyOrder(orderId),
                WebpayOrderReference.Session(orderId), total, new Uri(orderReturn), cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
        {
            await MarkUncertainAsync(orderId);
            return new(WebpayStartOutcome.Pending);
        }

        if (string.IsNullOrWhiteSpace(payment.Token) || payment.Token.Length > 128 ||
            payment.Token.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-')) ||
            !Uri.TryCreate(payment.Url, UriKind.Absolute, out var paymentUrl) ||
            payment.Url.Length > 2048 || paymentUrl.Scheme != Uri.UriSchemeHttps ||
            paymentUrl.Host != WebpayClient.IntegrationHost || !paymentUrl.IsDefaultPort || paymentUrl.UserInfo.Length != 0)
        {
            await MarkUncertainAsync(orderId);
            return new(WebpayStartOutcome.Pending);
        }

        var orders = db.PurchaseOrders.Where(order => order.Id == orderId);
        await orders.ExecuteUpdateAsync(update => update
            .SetProperty(order => order.WebpayToken, payment.Token)
            .SetProperty(order => order.WebpayUrl, payment.Url)
            .SetProperty(order => order.NextPaymentCheckAt,
                order => order.PaymentState == PurchasePaymentState.AwaitingPayment ? (DateTime?)checkAt : order.NextPaymentCheckAt),
            CancellationToken.None);
        var saved = await orders.AsNoTracking().SingleAsync(CancellationToken.None);
        return ResumeUntil(saved) > clock.GetUtcNow().UtcDateTime
            ? new(WebpayStartOutcome.Ready, payment)
            : new(WebpayStartOutcome.Pending);
    }

    internal static DateTime? ResumeUntil(PurchaseOrder order)
    {
        if (order.PaymentState != PurchasePaymentState.AwaitingPayment || order.ConfirmationRequested ||
            order.ReservationReleasedAt is not null || order.WebpayToken is null || order.WebpayUrl is null ||
            order.WebpayStartedAt is not { } startedAt)
            return null;

        var linkExpiresAt = startedAt.Add(WebpayClient.LinkLifetime);
        return linkExpiresAt < order.ReservedUntil ? linkExpiresAt : order.ReservedUntil;
    }

    private Task MarkUncertainAsync(Guid orderId)
    {
        // Without a token, retain the hold and never start a second transaction automatically.
        var now = clock.GetUtcNow().UtcDateTime;
        return db.PurchaseOrders.Where(order => order.Id == orderId && order.WebpayToken == null &&
                order.PaymentState == PurchasePaymentState.AwaitingPayment)
            .ExecuteUpdateAsync(update => update
                .SetProperty(order => order.PaymentState, PurchasePaymentState.PendingVerification)
                .SetProperty(order => order.PaymentUncertainSince, now)
                .SetProperty(order => order.NextPaymentCheckAt, now.AddMinutes(1)), CancellationToken.None);
    }

    private bool TryGetReturnUrl(out Uri? url) =>
        Uri.TryCreate(configuration["Webpay:ReturnUrl"], UriKind.Absolute, out url) &&
        url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0 && url.Query.Length == 0 &&
        url.Fragment.Length == 0 &&
        configuration.GetValue("Webpay:EnableStart", false) &&
        !string.IsNullOrWhiteSpace(configuration["Webpay:CommerceCode"]) &&
        !string.IsNullOrWhiteSpace(configuration["Webpay:ApiKey"]);
}

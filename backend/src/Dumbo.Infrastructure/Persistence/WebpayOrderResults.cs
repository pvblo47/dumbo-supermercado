using System.Text.Json;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Payments;
using Microsoft.EntityFrameworkCore;

namespace Dumbo.Infrastructure.Persistence;

public sealed record CheckoutOrderDetails(Guid OrderId, string Status, decimal Total, string Currency,
    DateTime ReservedUntil, DateTime? PaidAt, string? AuthorizationCode, IReadOnlyList<CheckoutReceiptLine> Lines,
    DateTime ServerTime, DateTime? WebpayPaymentUntil, DateTime? WebpayResumeUntil, bool CanCancel);

public sealed record CheckoutCancellationResult(bool SessionChanged, CheckoutOrderDetails? Order = null);

public sealed record CheckoutReceiptLine(string Sku, string Name, int Quantity, decimal UnitPrice)
{
    public decimal LineTotal => UnitPrice * Quantity;
}

public sealed record WebpayIncident(Guid OrderId, string Status, string BuyOrder, decimal Total, DateTime? StartedAt,
    DateTime? UncertainSince, bool CanConsultWebpay);

public enum WebpayReturnKind { StatusOnly, Payment, Abort }

public sealed class WebpayOrderResults(DumboDbContext db, WebpayClient webpay, TimeProvider clock)
{
    public async Task<CheckoutOrderDetails?> GetOrderAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await db.PurchaseOrders.AsNoTracking().Include(order => order.Lines)
            .SingleOrDefaultAsync(order => order.Id == orderId && order.ClientId == clientId, cancellationToken);
        if (order is null)
            return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var status = order.PaymentState;
        if (status == PurchasePaymentState.AwaitingPayment && (order.ConfirmationRequested || order.ReservedUntil <= now))
            status = order.WebpayStartedAt is null ? PurchasePaymentState.NotCompleted : PurchasePaymentState.PendingVerification;
        else if (status == PurchasePaymentState.WebpayAbortReported)
            status = PurchasePaymentState.CancellationRequested;
        else if (status == PurchasePaymentState.WebpayAbortReviewRequired)
            status = PurchasePaymentState.CancellationReviewRequired;

        var paymentUntil = order.WebpayToken is not null && order.WebpayStartedAt is { } startedAt
            ? startedAt.Add(WebpayClient.EstimatedPaymentWindow) : (DateTime?)null;
        return new CheckoutOrderDetails(order.Id, status.ToString(), order.Total, "CLP", order.ReservedUntil,
            order.PaidAt, order.AuthorizationCode, order.Lines.OrderBy(line => line.ProductId)
                .Select(line => new CheckoutReceiptLine(line.Sku, line.Name, line.Quantity, line.UnitPrice)).ToList(),
            now, paymentUntil, WebpayOrderStart.ResumeUntil(order), CanCancel(order, now));
    }

    public async Task<CheckoutCancellationResult> CancelAsync(Guid clientId, Guid sessionVersion, Guid orderId,
        CancellationToken cancellationToken)
    {
        var checkNow = false;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (!await CartStore.LockActiveClientAsync(db, clientId, sessionVersion, cancellationToken))
                return new(SessionChanged: true);

            var order = await db.PurchaseOrders.FromSql($"""
                SELECT * FROM purchase_orders WHERE id = {orderId} AND client_id = {clientId}
                FOR NO KEY UPDATE
                """).SingleOrDefaultAsync(cancellationToken);
            if (order is null)
                return new(SessionChanged: false);

            var now = clock.GetUtcNow().UtcDateTime;
            if (CanCancel(order, now))
            {
                if (order.WebpayStartedAt is null)
                {
                    order.PaymentState = PurchasePaymentState.Cancelled;
                    order.ReservationReleasedAt = now;
                }
                else
                {
                    order.PaymentState = PurchasePaymentState.CancellationRequested;
                    order.PaymentUncertainSince ??= now;
                    order.NextPaymentCheckAt = now;
                }

                await db.SaveChangesAsync(cancellationToken);
            }
            checkNow = order.WebpayToken is not null &&
                (order.PaymentState is PurchasePaymentState.CancellationRequested or PurchasePaymentState.WebpayAbortReported);
            await transaction.CommitAsync(cancellationToken);
        }
        db.ChangeTracker.Clear();

        if (checkNow)
            await CheckAsync(orderId, cancellationToken);
        return new(SessionChanged: false, Order: await GetOrderAsync(clientId, orderId, cancellationToken));
    }

    private static bool CanCancel(PurchaseOrder order, DateTime now) =>
        order.ReservationReleasedAt is null && !order.ConfirmationRequested && !order.ConfirmationAttempted &&
        (order.PaymentState is PurchasePaymentState.AwaitingPayment or PurchasePaymentState.PendingVerification) &&
        (order.WebpayStartedAt is not null || order.ReservedUntil > now);

    public async Task<Guid?> HandleReturnAsync(Guid? orderId, string? returnedToken, string? buyOrder, string? sessionId,
        WebpayReturnKind kind, CancellationToken cancellationToken)
    {
        if (orderId is null && Guid.TryParseExact(sessionId, "N", out var sessionOrder) &&
            buyOrder == WebpayOrderReference.BuyOrder(sessionOrder))
            orderId = sessionOrder;

        var started = db.PurchaseOrders.Where(order => order.WebpayStartedAt != null);
        if (orderId is { } knownOrderId)
            started = started.Where(order => order.Id == knownOrderId);
        if (returnedToken is not null)
            started = started.Where(order => order.WebpayToken == returnedToken);
        else if (orderId is null)
            return null;

        var order = await started.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (order is null)
            return null;
        if (order.WebpayToken is null || order.PaymentState is PurchasePaymentState.Paid or PurchasePaymentState.Refunded)
            return order.Id;

        var open = started.Where(candidate => candidate.Id == order.Id && candidate.ReservationReleasedAt == null &&
            !candidate.ConfirmationRequested && !candidate.ConfirmationAttempted);
        if (kind == WebpayReturnKind.Payment)
        {
            await open.Where(candidate => candidate.PaymentState != PurchasePaymentState.WebpayAbortReported &&
                    candidate.PaymentState != PurchasePaymentState.WebpayAbortReviewRequired &&
                    candidate.PaymentState != PurchasePaymentState.CancellationRequested &&
                    candidate.PaymentState != PurchasePaymentState.CancellationReviewRequired)
                .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.ConfirmationRequested, true), cancellationToken);
        }
        else if (kind == WebpayReturnKind.Abort && buyOrder == WebpayOrderReference.BuyOrder(order.Id) &&
                 sessionId == WebpayOrderReference.Session(order.Id))
        {
            var now = clock.GetUtcNow().UtcDateTime;
            // Remember the gateway's explicit abort return so retries can verify it even if status is temporarily unavailable.
            await open.ExecuteUpdateAsync(update => update
                .SetProperty(candidate => candidate.PaymentState, PurchasePaymentState.WebpayAbortReported)
                .SetProperty(candidate => candidate.PaymentUncertainSince, candidate => candidate.PaymentUncertainSince ?? now)
                .SetProperty(candidate => candidate.NextPaymentCheckAt, now), cancellationToken);
        }

        await CheckAsync(order.Id, cancellationToken);
        return order.Id;
    }

    public async Task CheckDueAsync(int batchSize, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var ids = await db.PurchaseOrders.Where(order => order.NextPaymentCheckAt <= now &&
                (order.PaymentCheckLeaseUntil == null || order.PaymentCheckLeaseUntil <= now))
            .OrderBy(order => order.NextPaymentCheckAt).ThenBy(order => order.Id)
            .Select(order => order.Id).Take(batchSize).ToListAsync(cancellationToken);

        foreach (var id in ids)
            await CheckAsync(id, cancellationToken, onlyIfDue: true);
    }

    public async Task<IReadOnlyList<WebpayIncident>> ListIncidentsAsync(CancellationToken cancellationToken)
    {
        var orders = await db.PurchaseOrders.AsNoTracking().Where(order =>
                order.PaymentState == PurchasePaymentState.ReviewRequired || order.PaymentState == PurchasePaymentState.StockIncident ||
                order.PaymentState == PurchasePaymentState.CancellationReviewRequired ||
                order.PaymentState == PurchasePaymentState.WebpayAbortReviewRequired)
            .OrderBy(order => order.WebpayStartedAt).Take(100).ToListAsync(cancellationToken);
        return orders.Select(order => new WebpayIncident(order.Id, order.PaymentState.ToString(),
            WebpayOrderReference.BuyOrder(order.Id), order.Total, order.WebpayStartedAt,
            order.PaymentUncertainSince, order.WebpayToken is not null)).ToList();
    }

    public async Task<string?> ReviewIncidentAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var orders = db.PurchaseOrders.AsNoTracking().Where(order => order.Id == orderId);
        var order = await orders.SingleOrDefaultAsync(cancellationToken);
        if (order?.PaymentState is not (PurchasePaymentState.ReviewRequired or PurchasePaymentState.StockIncident or
            PurchasePaymentState.CancellationReviewRequired or PurchasePaymentState.WebpayAbortReviewRequired))
            return null;

        await CheckAsync(orderId, cancellationToken);
        return (await orders.Select(candidate => candidate.PaymentState).SingleAsync(cancellationToken)).ToString();
    }

    private async Task CheckAsync(Guid orderId, CancellationToken cancellationToken, bool onlyIfDue = false)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var leaseUntil = now.AddMinutes(1).AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        var available = db.PurchaseOrders.Where(order => order.Id == orderId && order.WebpayStartedAt != null &&
            order.PaymentState != PurchasePaymentState.Paid && order.PaymentState != PurchasePaymentState.Refunded &&
            (order.PaymentCheckLeaseUntil == null || order.PaymentCheckLeaseUntil <= now));
        if (onlyIfDue)
            available = available.Where(order => order.NextPaymentCheckAt <= now);
        if (await available.ExecuteUpdateAsync(update => update.SetProperty(order => order.PaymentCheckLeaseUntil, leaseUntil),
                cancellationToken) == 0)
            return;

        var claimed = db.PurchaseOrders.Where(order => order.Id == orderId && order.PaymentCheckLeaseUntil == leaseUntil);
        var order = await claimed.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (order is null)
            return;

        var result = await ReadProviderResultAsync(order, claimed, cancellationToken);
        await ApplyResultAsync(order, leaseUntil, result, cancellationToken);
    }

    private async Task<WebpayResult?> ReadProviderResultAsync(PurchaseOrder order, IQueryable<PurchaseOrder> claimed,
        CancellationToken cancellationToken)
    {
        if (order.WebpayToken is not { } token)
            return null;

        var mayConfirm = order.ConfirmationRequested && order.ReservationReleasedAt is null;
        if (mayConfirm && !order.ConfirmationAttempted)
        {
            if (await claimed.ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.ConfirmationAttempted, true),
                    cancellationToken) == 0)
                return null;
            return await TryProviderAsync(webpay.ConfirmAsync, token, cancellationToken)
                ?? await TryProviderAsync(webpay.GetStatusAsync, token, cancellationToken);
        }

        var status = await TryProviderAsync(webpay.GetStatusAsync, token, cancellationToken);
        // An earlier confirmation may have failed before reaching Webpay. Retry the same token only if the bank still reports it initialized.
        if (mayConfirm && status?.Status == "INITIALIZED" && MatchesOrder(status, order))
            return await TryProviderAsync(webpay.ConfirmAsync, token, cancellationToken) ?? status;

        return status;
    }

    private static async Task<WebpayResult?> TryProviderAsync(Func<string, CancellationToken, Task<WebpayResult>> operation,
        string token, CancellationToken cancellationToken)
    {
        try
        {
            return await operation(token, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
        {
            return null;
        }
    }

    private async Task ApplyResultAsync(PurchaseOrder checkedOrder, DateTime leaseUntil, WebpayResult? result,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await PurchaseReservations.LockClientAsync(db, checkedOrder.ClientId, cancellationToken);
        // Take the order lock after the same customer lock used by cart writes, account deletion and starts.
        var locks = await db.Database.SqlQuery<Guid>($"""
            SELECT id FROM purchase_orders WHERE id = {checkedOrder.Id} AND payment_check_lease_until = {leaseUntil}
            FOR NO KEY UPDATE
            """).ToListAsync(cancellationToken);
        if (locks.Count == 0)
            return;

        var order = await db.PurchaseOrders.Include(candidate => candidate.Lines)
            .SingleAsync(candidate => candidate.Id == checkedOrder.Id, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        var bankMatches = result is not null && MatchesOrder(result, order);
        var initializedWithoutAuthorization = bankMatches && result is { IsInitializedWithoutAuthorization: true };
        if (order.PaymentState == PurchasePaymentState.StockIncident)
        {
            if (bankMatches && result is { Status: "REVERSED" or "NULLIFIED" })
                order.PaymentState = PurchasePaymentState.Refunded;
        }
        else if (result is not null && result.IsApprovedFor(WebpayOrderReference.BuyOrder(order.Id),
                     WebpayOrderReference.Session(order.Id), order.Total))
        {
            await CompletePurchaseAsync(order, result, now, cancellationToken);
        }
        else if (bankMatches && result is not null &&
                 (result.Status is "REVERSED" or "NULLIFIED" || result.Status == "FAILED" && result.ResponseCode != 0 ||
                  IsUnpaidAbort(checkedOrder, order, result)))
        {
            order.PaymentState = order.PaymentState is PurchasePaymentState.CancellationRequested or
                PurchasePaymentState.CancellationReviewRequired or PurchasePaymentState.WebpayAbortReported or
                PurchasePaymentState.WebpayAbortReviewRequired or PurchasePaymentState.Cancelled
                ? PurchasePaymentState.Cancelled : PurchasePaymentState.NotCompleted;
            order.ReservationReleasedAt ??= now;
            order.NextPaymentCheckAt = null;
        }
        else if (initializedWithoutAuthorization && IsShopCancellation(checkedOrder.PaymentState) &&
                 IsShopCancellation(order.PaymentState) && !order.ConfirmationRequested && !order.ConfirmationAttempted)
        {
            // The customer's cancellation already blocks any new commit for this token.
            // Release the cart and continue checking for a late bank result.
            order.PaymentState = PurchasePaymentState.Cancelled;
            order.ReservationReleasedAt ??= now;
            ScheduleUncertainCheck(order, now, initializedWithoutAuthorization);
        }
        else if (order.PaymentState == PurchasePaymentState.Cancelled && order.NextPaymentCheckAt is not null)
        {
            ScheduleUncertainCheck(order, now, initializedWithoutAuthorization);
        }
        else if (order.PaymentState is not (PurchasePaymentState.NotCompleted or PurchasePaymentState.ReviewRequired or
            PurchasePaymentState.Cancelled or PurchasePaymentState.CancellationReviewRequired or PurchasePaymentState.WebpayAbortReviewRequired))
        {
            ScheduleUncertainCheck(order, now);
        }

        order.PaymentCheckLeaseUntil = null;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private async Task CompletePurchaseAsync(PurchaseOrder order, WebpayResult result, DateTime now,
        CancellationToken cancellationToken)
    {
        // Same product order as reservation creation. Payment calls happen before entering this transaction.
        var ids = await db.Database.SqlQuery<int>($"""
            SELECT product.id FROM products AS product
            JOIN purchase_order_lines AS line ON line.product_id = product.id
            WHERE line.order_id = {order.Id}
            ORDER BY product.id
            FOR NO KEY UPDATE OF product
            """).ToListAsync(cancellationToken);

        var stock = await db.Set<Product>().Where(product => ids.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, product => product.Stock, cancellationToken);
        var otherHolds = await db.Holding(now).Where(candidate => candidate.Id != order.Id)
            .SelectMany(candidate => candidate.Lines).Where(line => ids.Contains(line.ProductId))
            .GroupBy(line => line.ProductId)
            .Select(group => new { ProductId = group.Key, Units = group.Sum(line => (long)line.Quantity) })
            .ToDictionaryAsync(group => group.ProductId, group => group.Units, cancellationToken);

        var wasHolding = order.ReservationReleasedAt is null;
        order.NextPaymentCheckAt = null;
        order.ReservationReleasedAt ??= now;
        order.AuthorizationCode = result.AuthorizationCode is { Length: <= 6 } ? result.AuthorizationCode : null;
        if (order.Lines.Any(line => stock.GetValueOrDefault(line.ProductId) - otherHolds.GetValueOrDefault(line.ProductId) < line.Quantity))
        {
            order.PaymentState = PurchasePaymentState.StockIncident;
            return;
        }

        await db.Database.ExecuteSqlAsync($"""
            UPDATE products AS product SET stock = product.stock - line.quantity
            FROM purchase_order_lines AS line WHERE line.order_id = {order.Id} AND product.id = line.product_id
            """, cancellationToken);

        // A late approval after releasing the hold must not clear a newer cart.
        if (wasHolding)
            await db.CartItems.Where(item => item.ClientId == order.ClientId).ExecuteDeleteAsync(cancellationToken);

        order.PaymentState = PurchasePaymentState.Paid;
        order.PaidAt = now;
        var email = await db.Users.Where(user => user.Id == order.ClientId).Select(user => user.Email).SingleAsync(cancellationToken);
        db.EmailOutbox.Add(EmailOutboxItem.CreateReceipt(order, email, now));
    }

    private static bool MatchesOrder(WebpayResult result, PurchaseOrder order) =>
        result.Matches(WebpayOrderReference.BuyOrder(order.Id), WebpayOrderReference.Session(order.Id), order.Total);

    // Integration may keep a genuinely aborted attempt as INITIALIZED, with no authorization fields.
    // The status query must have started after we received that specific return.
    private static bool IsUnpaidAbort(PurchaseOrder checkedOrder, PurchaseOrder order, WebpayResult result) =>
        (checkedOrder.PaymentState is PurchasePaymentState.WebpayAbortReported or PurchasePaymentState.WebpayAbortReviewRequired) &&
        (order.PaymentState is PurchasePaymentState.WebpayAbortReported or PurchasePaymentState.WebpayAbortReviewRequired) &&
        !order.ConfirmationRequested && !order.ConfirmationAttempted &&
        result is { Status: "INITIALIZED", ResponseCode: null, AuthorizationCode: null or "" };

    private static bool IsShopCancellation(PurchasePaymentState state) =>
        state is PurchasePaymentState.CancellationRequested or PurchasePaymentState.CancellationReviewRequired;

    private static void ScheduleUncertainCheck(PurchaseOrder order, DateTime now, bool initializedWithoutAuthorization = false)
    {
        DateTime? lastCheck = null;
        if (order.PaymentState == PurchasePaymentState.Cancelled && initializedWithoutAuthorization)
        {
            var webpayUntil = order.WebpayStartedAt?.Add(WebpayClient.EstimatedPaymentWindow);
            lastCheck = webpayUntil is { } deadline && deadline > order.ReservedUntil ? deadline : order.ReservedUntil;
            if (now >= lastCheck)
            {
                order.NextPaymentCheckAt = null;
                return;
            }
        }

        var since = order.PaymentUncertainSince ??= now;
        var minutes = (now - since).TotalMinutes;
        if (minutes >= 24 * 60)
        {
            order.PaymentState = order.PaymentState switch
            {
                PurchasePaymentState.WebpayAbortReported => PurchasePaymentState.WebpayAbortReviewRequired,
                PurchasePaymentState.CancellationRequested or PurchasePaymentState.Cancelled => PurchasePaymentState.CancellationReviewRequired,
                _ => PurchasePaymentState.ReviewRequired
            };
            order.NextPaymentCheckAt = null;
            return;
        }

        if (order.PaymentState is not (PurchasePaymentState.CancellationRequested or PurchasePaymentState.WebpayAbortReported or
            PurchasePaymentState.Cancelled))
            order.PaymentState = PurchasePaymentState.PendingVerification;
        var nextMinute = minutes < 1 ? 1 : minutes < 5 ? 5 : minutes < 15 ? 15 : (Math.Floor(minutes / 15) + 1) * 15;
        var nextCheck = since.AddMinutes(Math.Min(24 * 60, nextMinute));
        order.NextPaymentCheckAt = lastCheck is { } finalCheck && finalCheck < nextCheck ? finalCheck : nextCheck;
    }
}

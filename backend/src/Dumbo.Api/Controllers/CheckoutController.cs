using System.Security.Claims;
using Dumbo.Application.Carts;
using Dumbo.Application.Security;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dumbo.Api.Controllers;

[ApiController]
[Route("api/checkout")]
[Authorize(Roles = nameof(UserRole.Client))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CheckoutController(ReviewCheckoutUseCase reviewCheckout, ReserveCheckoutUseCase reserveCheckout)
    : ControllerBase
{
    [HttpGet("review")]
    [ProducesResponseType<CheckoutReviewResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Review([FromServices] WebpayOrderStart start, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId))
            return Unauthorized();

        var review = await reviewCheckout.ExecuteAsync(clientId, cancellationToken);
        return Ok(new CheckoutReviewResponse(review.Cart, review.CanProceed, review.Issue, start.IsEnabled,
            review.Cart.ActiveOrderId));
    }

    [HttpPost("orders")]
    [ProducesResponseType<CheckoutReservation>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reserve([FromBody] ConfirmedCheckout request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId) ||
            !Guid.TryParse(User.FindFirstValue(JwtSettings.SessionVersionClaim), out var sessionVersion))
            return Unauthorized();

        var result = await reserveCheckout.ExecuteAsync(clientId, sessionVersion, request.ConfirmedTotal, cancellationToken);
        return result.Outcome switch
        {
            ReserveCheckoutOutcome.Reserved => Ok(result.Reservation),
            ReserveCheckoutOutcome.SessionChanged => Unauthorized(),
            ReserveCheckoutOutcome.EmptyCart => CheckoutProblem("CART_EMPTY", "Tu carrito está vacío"),
            ReserveCheckoutOutcome.TotalChanged => CheckoutProblem("TOTAL_CHANGED", "El total cambió. Revisa tu compra nuevamente"),
            ReserveCheckoutOutcome.InsufficientStock => CheckoutProblem("INSUFFICIENT_STOCK",
                "Uno o más productos en el carrito no cuentan con stock suficiente para completar la compra"),
            ReserveCheckoutOutcome.ReservationActive => CheckoutProblem("RESERVATION_ACTIVE", "Ya tienes una reserva activa"),
            ReserveCheckoutOutcome.InvalidAmount => CheckoutProblem("INVALID_PAYMENT_AMOUNT",
                "Confirma un monto válido en pesos chilenos", StatusCodes.Status400BadRequest),
            _ => throw new InvalidOperationException("Resultado desconocido al reservar el pedido.")
        };
    }

    private ObjectResult CheckoutProblem(string code, string title, int status = StatusCodes.Status409Conflict) =>
        Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });

    [HttpPost("orders/{orderId:guid}/webpay")]
    public async Task<IActionResult> StartWebpay(Guid orderId, [FromServices] WebpayOrderStart start,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId) ||
            !Guid.TryParse(User.FindFirstValue(JwtSettings.SessionVersionClaim), out var sessionVersion))
            return Unauthorized();

        var result = await start.ExecuteAsync(clientId, sessionVersion, orderId, cancellationToken);
        return result.Outcome switch
        {
            WebpayStartOutcome.Ready => Ok(result.Payment),
            WebpayStartOutcome.Unauthorized => Unauthorized(),
            WebpayStartOutcome.NotFound => NotFound(),
            WebpayStartOutcome.Expired => CheckoutProblem("RESERVATION_EXPIRED", "La reserva venció. Revisa tu compra nuevamente"),
            WebpayStartOutcome.Pending => CheckoutProblem("PAYMENT_PENDING", "El inicio del pago está en verificación"),
            _ => CheckoutProblem("WEBPAY_UNAVAILABLE", "Webpay todavía no está habilitado", StatusCodes.Status503ServiceUnavailable)
        };
    }

    [HttpGet("orders/{orderId:guid}")]
    [ProducesResponseType<CheckoutOrderDetails>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrder(Guid orderId, [FromServices] WebpayOrderResults orders,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId))
            return Unauthorized();

        var order = await orders.GetOrderAsync(clientId, orderId, cancellationToken);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpPost("orders/{orderId:guid}/cancel")]
    [ProducesResponseType<CheckoutOrderDetails>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(Guid orderId, [FromServices] WebpayOrderResults orders,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId) ||
            !Guid.TryParse(User.FindFirstValue(JwtSettings.SessionVersionClaim), out var sessionVersion))
            return Unauthorized();

        var result = await orders.CancelAsync(clientId, sessionVersion, orderId, cancellationToken);
        if (result.SessionChanged)
            return Unauthorized();

        return result.Order is { } order ? Ok(order) : NotFound();
    }

    public sealed record ConfirmedCheckout(decimal ConfirmedTotal);
    public sealed record CheckoutReviewResponse(CartSummary Cart, bool CanProceed, CheckoutIssue? Issue,
        bool PaymentEnabled, Guid? ActiveOrderId);
}

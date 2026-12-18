using System.Security.Claims;
using Dumbo.Api.Contracts;
using Dumbo.Application.Abstractions;
using Dumbo.Application.Carts;
using Dumbo.Application.Security;
using Dumbo.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dumbo.Api.Controllers;

[ApiController]
[Route("api/cart")]
[Authorize(Roles = nameof(UserRole.Client))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CartController(
    ICartStore store,
    AddCartItemUseCase addItem,
    SetCartItemQuantityUseCase setQuantity,
    RemoveCartItemUseCase removeItem) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<CartSummary>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId))
            return Unauthorized();

        return Ok(await store.GetAsync(clientId, cancellationToken));
    }

    [HttpPost("items")]
    [ProducesResponseType<CartSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Add([FromBody] AddCartItemRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId) ||
            !Guid.TryParse(User.FindFirstValue(JwtSettings.SessionVersionClaim), out var sessionVersion))
            return Unauthorized();

        var productId = request.ProductId.GetValueOrDefault();
        var result = await addItem.ExecuteAsync(
            clientId, sessionVersion, productId, request.Quantity.GetValueOrDefault(), cancellationToken);

        return result.Outcome switch
        {
            AddCartItemOutcome.Added => Ok(result.Cart),
            AddCartItemOutcome.Invalid => ValidationFailure(result.Errors!),
            AddCartItemOutcome.ProductNotFound => Problem(
                statusCode: StatusCodes.Status404NotFound, title: "Producto no encontrado",
                extensions: new Dictionary<string, object?> { ["code"] = "PRODUCT_NOT_FOUND" }),
            AddCartItemOutcome.InsufficientStock => InsufficientStock(productId, result.AvailableStock),
            AddCartItemOutcome.CartLocked => CartLocked(),
            _ => Unauthorized()
        };
    }

    /// <summary>
    /// Replaces the quantity of a line item in the customer's own cart (does not increment).
    /// Returns 404 if the item is not in the cart, or 409 if the requested quantity exceeds
    /// available stock, leaving the cart unchanged.
    /// </summary>
    [HttpPut("items/{productId}")]
    [ProducesResponseType<CartSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        int productId, [FromBody] UpdateCartItemRequest request, CancellationToken cancellationToken)
    {
        // Always derive the cart owner from the token (NF02), never from the request body or route.
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId) ||
            !Guid.TryParse(User.FindFirstValue(JwtSettings.SessionVersionClaim), out var sessionVersion))
            return Unauthorized();

        var result = await setQuantity.ExecuteAsync(
            clientId, sessionVersion, productId, request.Quantity.GetValueOrDefault(), cancellationToken);

        return result.Outcome switch
        {
            SetCartItemQuantityOutcome.Updated => Ok(result.Cart),
            SetCartItemQuantityOutcome.Invalid => ValidationFailure(result.Errors!),
            SetCartItemQuantityOutcome.ItemNotFound => Problem(
                statusCode: StatusCodes.Status404NotFound, title: "El producto no está en tu carrito",
                extensions: new Dictionary<string, object?> { ["code"] = "CART_ITEM_NOT_FOUND" }),
            SetCartItemQuantityOutcome.InsufficientStock => InsufficientStock(productId, result.AvailableStock),
            SetCartItemQuantityOutcome.CartLocked => CartLocked(),
            _ => Unauthorized()
        };
    }

    /// <summary>
    /// Removes a line item from the customer's own cart. Idempotent: if the item is already absent,
    /// returns 200 with the current cart (RF-005 contract) so repeating "Remove" never errors.
    /// </summary>
    [HttpDelete("items/{productId}")]
    [ProducesResponseType<CartSummary>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove(int productId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId) ||
            !Guid.TryParse(User.FindFirstValue(JwtSettings.SessionVersionClaim), out var sessionVersion))
            return Unauthorized();

        var result = await removeItem.ExecuteAsync(clientId, sessionVersion, productId, cancellationToken);

        return result.Outcome switch
        {
            RemoveCartItemOutcome.Removed => Ok(result.Cart),
            RemoveCartItemOutcome.Invalid => ValidationFailure(result.Errors!),
            RemoveCartItemOutcome.CartLocked => CartLocked(),
            _ => Unauthorized()
        };
    }

    // Shared 400 validation problem response across cart mutations.
    private ActionResult ValidationFailure(Dictionary<string, string[]> errors) =>
        ValidationProblem(new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Hay datos que corregir",
            Extensions = { ["code"] = "VALIDATION_ERROR" }
        });

    // Contract 409 response: includes productId and availableStock so Angular can refresh the line.
    private ObjectResult InsufficientStock(int productId, int? availableStock) =>
        Problem(
            statusCode: StatusCodes.Status409Conflict, title: "La cantidad seleccionada supera el stock disponible",
            extensions: new Dictionary<string, object?>
            {
                ["code"] = "INSUFFICIENT_STOCK",
                ["productId"] = productId,
                ["availableStock"] = availableStock
            });

    private ObjectResult CartLocked() => Problem(
        statusCode: StatusCodes.Status409Conflict, title: "Tu carrito está bloqueado mientras tengas una compra en curso",
        extensions: new Dictionary<string, object?> { ["code"] = "CART_LOCKED" });
}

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
public sealed class CartController(ICartStore store, AddCartItemUseCase addItem) : ControllerBase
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
            AddCartItemOutcome.Invalid => ValidationProblem(new ValidationProblemDetails(result.Errors!)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Hay datos que corregir",
                Extensions = { ["code"] = "VALIDATION_ERROR" }
            }),
            AddCartItemOutcome.ProductNotFound => Problem(
                statusCode: StatusCodes.Status404NotFound, title: "Producto no encontrado",
                extensions: new Dictionary<string, object?> { ["code"] = "PRODUCT_NOT_FOUND" }),
            AddCartItemOutcome.InsufficientStock => Problem(
                statusCode: StatusCodes.Status409Conflict, title: "La cantidad seleccionada supera el stock disponible",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "INSUFFICIENT_STOCK",
                    ["productId"] = productId,
                    ["availableStock"] = result.AvailableStock
                }),
            _ => Unauthorized()
        };
    }
}

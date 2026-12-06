using System.Security.Claims;
using Dumbo.Application.Carts;
using Dumbo.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dumbo.Api.Controllers;

[ApiController]
[Route("api/checkout")]
[Authorize(Roles = nameof(UserRole.Client))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CheckoutController(ReviewCheckoutUseCase reviewCheckout) : ControllerBase
{
    [HttpGet("review")]
    [ProducesResponseType<CheckoutReview>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Review(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var clientId))
            return Unauthorized();

        return Ok(await reviewCheckout.ExecuteAsync(clientId, cancellationToken));
    }
}

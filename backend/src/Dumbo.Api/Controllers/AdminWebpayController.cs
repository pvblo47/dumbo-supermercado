using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dumbo.Api.Controllers;

[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/payments/incidents")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminWebpayController(WebpayOrderResults orders) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await orders.ListIncidentsAsync(cancellationToken));

    [HttpPost("{orderId:guid}/review")]
    public async Task<IActionResult> Review(Guid orderId, CancellationToken cancellationToken)
    {
        var status = await orders.ReviewIncidentAsync(orderId, cancellationToken);
        return status is null ? NotFound() : Ok(new { orderId, status });
    }
}

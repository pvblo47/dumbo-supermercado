using Dumbo.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dumbo.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/reports")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ReportsController(IReportReader reports) : ControllerBase
{
    [HttpGet("summary")]
    public Task<IActionResult> Summary([FromQuery] ReportFilters filters, CancellationToken ct) =>
        Read(ReportKind.Summary, filters, ct);

    [HttpGet("products")]
    public Task<IActionResult> Products([FromQuery] ReportFilters filters, CancellationToken ct) =>
        Read(ReportKind.Products, filters, ct);

    [HttpGet("categories")]
    public Task<IActionResult> Categories([FromQuery] ReportFilters filters, CancellationToken ct) =>
        Read(ReportKind.Categories, filters, ct);

    [HttpGet("stock-by-category")]
    public Task<IActionResult> Stock([FromQuery] ReportFilters filters, CancellationToken ct) =>
        Read(ReportKind.Stock, filters, ct);

    private async Task<IActionResult> Read(ReportKind kind, ReportFilters filters, CancellationToken ct)
    {
        if (filters.From > filters.To)
            return BadRequest(new { code = "INVALID_PERIOD", message = "La fecha inicial supera la final." });

        if (kind == ReportKind.Stock && (filters.From.HasValue || filters.To.HasValue))
            return BadRequest(new { code = "STOCK_SNAPSHOT", message = "El stock corresponde al último corte." });

        var result = await reports.ReadAsync(kind, filters.From, filters.To,
            string.IsNullOrWhiteSpace(filters.Category) ? null : filters.Category.Trim(), ct);
        if (result is null)
            return Problem(statusCode: 503, title: "El servicio de reportes no está disponible.");

        return Ok(result.Value);
    }
}

public sealed record ReportFilters(DateOnly? From, DateOnly? To, string? Category);

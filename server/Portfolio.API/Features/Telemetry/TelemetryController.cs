using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Portfolio.API.Features.Telemetry;

[ApiController]
[Route("api/[controller]")]
public class TelemetryController : ControllerBase
{
    private readonly ITelemetryService _telemetryService;

    public TelemetryController(ITelemetryService telemetryService)
    {
        _telemetryService = telemetryService;
    }

    [AllowAnonymous]
    [HttpPost("visit")]
    [EnableRateLimiting("telemetry-rate-limit")]
    [RequestSizeLimit(10_240)]
    public async Task<IActionResult> TrackVisit(
        [FromBody] VisitorPingDto dto,
        [FromServices] IValidator<VisitorPingDto> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(dto, cancellationToken);
        if (!validation.IsValid) return BadRequest(validation.ToDictionary());

        await _telemetryService.TrackVisitAsync(dto, HttpContext, cancellationToken);
        return Ok(new { ok = true });
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet("visits")]
    public async Task<ActionResult<VisitPage>> GetVisits(
        [FromQuery] VisitQuery query,
        [FromServices] IValidator<VisitQuery> validator,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid) return BadRequest(validation.ToDictionary());

        return Ok(await _telemetryService.GetVisitsAsync(query, cancellationToken));
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet("summary")]
    public async Task<ActionResult<AnalyticsSummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        var summary = await _telemetryService.GetAnalyticsSummaryAsync(cancellationToken);
        return Ok(summary);
    }
}

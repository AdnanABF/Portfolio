namespace Portfolio.API.Features.Telemetry;

public interface ITelemetryService
{
    Task TrackVisitAsync(VisitorPingDto dto, HttpContext httpContext, CancellationToken cancellationToken = default);
    /// <summary>One page of recorded visits, newest first, with totals for the date range and search.</summary>
    Task<VisitPage> GetVisitsAsync(VisitQuery query, CancellationToken cancellationToken = default);
    Task<AnalyticsSummaryDto> GetAnalyticsSummaryAsync(CancellationToken cancellationToken = default);
}

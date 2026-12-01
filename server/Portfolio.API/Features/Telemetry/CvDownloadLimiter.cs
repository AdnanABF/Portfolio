using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Portfolio.API.Features.Telemetry;

/// <summary>
/// The CV download limits: one per person (address and browser) and a higher one per address. The CV shares its
/// endpoint with every other uploaded file, so the limit is applied here, once the file is known to be the CV,
/// instead of by the endpoint rate limiter.
/// </summary>
public sealed class CvDownloadLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<(string Ip, string UserAgent)> _limiter;

    public CvDownloadLimiter(IOptions<CvDownloadOptions> options)
    {
        var o = options.Value;

        var person = PartitionedRateLimiter.Create<(string Ip, string UserAgent), string>(key =>
            o.PersonLimit <= 0
                ? RateLimitPartition.GetNoLimiter($"{key.Ip}|{key.UserAgent}")
                : RateLimitPartition.GetFixedWindowLimiter($"{key.Ip}|{key.UserAgent}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = o.PersonLimit,
                    Window = TimeSpan.FromMinutes(Math.Max(1, o.PersonWindowMinutes)),
                    QueueLimit = 0
                }));

        var network = PartitionedRateLimiter.Create<(string Ip, string UserAgent), string>(key =>
            o.NetworkLimitPerHour <= 0
                ? RateLimitPartition.GetNoLimiter(key.Ip)
                : RateLimitPartition.GetFixedWindowLimiter(key.Ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = o.NetworkLimitPerHour,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0
                }));

        _limiter = PartitionedRateLimiter.CreateChained(person, network);
    }

    /// <summary>Takes one download from both limits; false when either is used up.</summary>
    public bool TryAcquire(string ip, string userAgent)
    {
        using var lease = _limiter.AttemptAcquire((ip, userAgent));
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}

using System.Security.Claims;
using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;
using Portfolio.API.Infrastructure.Extensions;
using Portfolio.API.Infrastructure.Visitors;

namespace Portfolio.API.Infrastructure.Logging;

public class ActivityLogger : IActivityLogger
{
    private readonly AppDbContext _context;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClientDetailsReader _clients;
    private readonly ILogger<ActivityLogger> _logger;

    public ActivityLogger(AppDbContext context, IHttpContextAccessor httpContextAccessor, IClientDetailsReader clients, ILogger<ActivityLogger> logger)
    {
        _context = context;
        _httpContextAccessor = httpContextAccessor;
        _clients = clients;
        _logger = logger;
    }

    public async Task LogAsync(string action, string entityType, string entityId, string summary, string? detailsJson = null, string? actor = null)
    {
        try
        {
            var httpContext = _httpContextAccessor.HttpContext;
            var userIdStr = httpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            Guid? userId = Guid.TryParse(userIdStr, out var u) ? u : null;
            var userEmail = httpContext?.User?.FindFirstValue(ClaimTypes.Email) ?? actor ?? "system";

            var ip = httpContext.GetClientIpAddress();
            var userAgent = httpContext?.Request?.Headers["User-Agent"].ToString() ?? "";
            var deviceInfo = _clients.ReadDevice(userAgent, httpContext?.Request?.Headers).DeviceSummary();

            var entry = new ActivityLog
            {
                UserId = userId,
                UserEmail = Cut(userEmail, 100),
                Action = Cut(action, 50),
                EntityType = Cut(entityType, 100),
                EntityId = Cut(entityId, 100),
                Summary = Cut(summary, 500),
                DetailsJson = detailsJson,
                IpAddress = ip,
                DeviceInfo = Cut(deviceInfo, 100),
                Timestamp = DateTime.UtcNow
            };

            await _context.ActivityLogs.AddAsync(entry);
            await _context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record activity audit log");
        }
    }

    /// <summary>Keeps a value inside its column: a too long one would make the whole entry fail to save.</summary>
    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}

using Portfolio.API.Core.Data;
using Portfolio.API.Core.Entities;

namespace Portfolio.API.Infrastructure.Logging;

/// <summary>
/// Adds an entry to the System Logs page for something that is not an error but needs the owner's attention (a
/// visitor hitting a rate limit, an email that failed). Unhandled exceptions are written by GlobalExceptionHandler.
/// </summary>
public interface ISystemLogWriter
{
    Task WarnAsync(string message, string? path = null, string? httpMethod = null, int? statusCode = null, string? ipAddress = null);
}

public class SystemLogWriter : ISystemLogWriter
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SystemLogWriter> _logger;

    public SystemLogWriter(IServiceScopeFactory scopes, ILogger<SystemLogWriter> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task WarnAsync(string message, string? path = null, string? httpMethod = null, int? statusCode = null, string? ipAddress = null)
    {
        try
        {
            // Its own scope: this may run after the request has finished (an alert email sent once the file went out).
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SystemLogs.Add(new SystemLog
            {
                Level = "Warning",
                Message = message,
                Path = Cut(path, 255),
                HttpMethod = Cut(httpMethod, 10),
                StatusCode = statusCode,
                IpAddress = Cut(ipAddress, 50),
                Timestamp = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // The system log is a convenience; failing to write it must not fail anything else.
            _logger.LogWarning(ex, "Could not write a system log entry: {Message}", message);
        }
    }

    private static string? Cut(string? value, int max) => value == null || value.Length <= max ? value : value[..max];
}

using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Logging;

// Stub (#15): logs nothing yet.
public class OutboundCallLogger : IOutboundCallLogger
{
    private readonly ILogger _logger;

    public OutboundCallLogger(ILoggerFactory loggerFactory)
    {
        _logger = loggerFactory.CreateLogger("AIBookstore.Outbound");
    }

    public void Log(OutboundCall call)
    {
    }

    public Task<T> TrackAsync<T>(string target, string operation,
        Func<CancellationToken, Task<T>> action, CancellationToken ct = default) => action(ct);

    public Task TrackAsync(string target, string operation,
        Func<CancellationToken, Task> action, CancellationToken ct = default) => action(ct);
}

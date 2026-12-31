using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Logging;

public class OutboundCallLogger : IOutboundCallLogger
{
    private const string Template =
        "Outbound {Kind} {Target} {Operation} {Outcome} in {DurationMs} ms (status {StatusCode}, error {ErrorType})";

    private readonly ILogger _logger;

    public OutboundCallLogger(ILoggerFactory loggerFactory)
    {
        _logger = loggerFactory.CreateLogger("AIBookstore.Outbound");
    }

    public void Log(OutboundCall call)
    {
        try
        {
            var level = call.Outcome switch
            {
                OutboundOutcome.Success => LogLevel.Information,
                OutboundOutcome.Cancelled => LogLevel.Warning,
                _ when call.Kind == "http" && call.StatusCode is not null => LogLevel.Warning,
                _ => LogLevel.Error,
            };

            _logger.Log(level, Template, call.Kind, call.Target, call.Operation, call.Outcome,
                call.Duration.TotalMilliseconds, call.StatusCode, call.ErrorType);
        }
        catch (Exception ex)
        {
            // Logging failure must never reach the caller.
            LoggingFailSafe.Report("OutboundCallLogger", ex);
        }
    }

    public async Task<T> TrackAsync<T>(string target, string operation,
        Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        var started = Stopwatch.GetTimestamp();
        T result;
        try
        {
            result = await action(ct);
        }
        catch (Exception ex)
        {
            var outcome = ex is OperationCanceledException && ct.IsCancellationRequested
                ? OutboundOutcome.Cancelled
                : OutboundOutcome.Failure;
            SafeLog(target, operation, started, outcome, ex);
            throw;
        }

        SafeLog(target, operation, started, OutboundOutcome.Success, null);
        return result;
    }

    public Task TrackAsync(string target, string operation,
        Func<CancellationToken, Task> action, CancellationToken ct = default) =>
        TrackAsync(target, operation, async token =>
        {
            await action(token);
            return true;
        }, ct);

    private void SafeLog(string target, string operation, long started, OutboundOutcome outcome, Exception? error)
    {
        try
        {
            Log(new OutboundCall("sdk", target, operation, Stopwatch.GetElapsedTime(started), outcome,
                (error as SqlException)?.Number, error?.GetType().Name));
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("OutboundCallLogger", ex);
        }
    }
}

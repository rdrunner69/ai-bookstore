using AIBookstore.Application.Logging;
using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Logging;

public class LogService<T> : ILogService<T>
{
    private readonly ILogger<T> _logger;

    public LogService(ILogger<T> logger)
    {
        _logger = logger;
    }

    public void Trace(string messageTemplate, params object?[] args)
    {
        Log(LogLevel.Trace, messageTemplate, args, null);
    }

    public void Debug(string messageTemplate, params object?[] args)
    {
        Log(LogLevel.Debug, messageTemplate, args, null);
    }

    public void Info(string messageTemplate, params object?[] args)
    {
        Log(LogLevel.Information, messageTemplate, args, null);
    }

    public void Warning(string messageTemplate, params object?[] args)
    {
        Log(LogLevel.Warning, messageTemplate, args, null);
    }

    public void Error(Exception? exception, string messageTemplate, params object?[] args)
    {
        Log(LogLevel.Error, messageTemplate, args, exception);
    }

    private void Log(LogLevel level, string messageTemplate, object?[] args, Exception? exception)
    {
        try
        {
            _logger.Log(level, exception, messageTemplate, ExceptionArguments.Clean(args));
        }
        catch (Exception ex)
        {
            // Logging failure must never reach the caller.
            LoggingFailSafe.Report("LogService", ex);
        }
    }
}
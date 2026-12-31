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
        throw new NotImplementedException();
    }

    public void Debug(string messageTemplate, params object?[] args)
    {
        throw new NotImplementedException();
    }

    public void Info(string messageTemplate, params object?[] args)
    {
        throw new NotImplementedException();
    }

    public void Warning(string messageTemplate, params object?[] args)
    {
        throw new NotImplementedException();
    }

    public void Error(Exception? exception, string messageTemplate, params object?[] args)
    {
        throw new NotImplementedException();
    }
}
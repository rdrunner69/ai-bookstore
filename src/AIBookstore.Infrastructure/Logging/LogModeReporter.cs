using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Logging;

public class LogModeReporter(ILogger<LogModeReporter> logger, LogMode mode, string? rawValue, bool recognised)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!recognised)
                logger.LogWarning("Unknown Logging:Mode '{Value}', using Normal", rawValue);
            logger.LogInformation("Logging mode {Mode}", mode);
        }
        catch (Exception ex)
        {
            // Logging failure must never stop startup.
            LoggingFailSafe.Report("LogModeReporter", ex);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
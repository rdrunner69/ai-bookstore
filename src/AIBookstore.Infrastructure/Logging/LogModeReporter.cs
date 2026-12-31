using Microsoft.Extensions.Hosting;

namespace AIBookstore.Infrastructure.Logging;

public class LogModeReporter : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

    public Task StopAsync(CancellationToken cancellationToken) => throw new NotImplementedException();
}
namespace AIBookstore.Infrastructure.Logging;

public interface IOutboundCallLogger
{
    void Log(OutboundCall call);

    Task<T> TrackAsync<T>(string target, string operation,
        Func<CancellationToken, Task<T>> action, CancellationToken ct = default);

    Task TrackAsync(string target, string operation,
        Func<CancellationToken, Task> action, CancellationToken ct = default);
}
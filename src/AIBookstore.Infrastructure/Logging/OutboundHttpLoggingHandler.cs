using System.Diagnostics;

namespace AIBookstore.Infrastructure.Logging;

// Never logs query strings, fragments, user info, headers, bodies or exception messages.
public class OutboundHttpLoggingHandler : DelegatingHandler
{
    private readonly IOutboundCallLogger _logger;

    public OutboundHttpLoggingHandler(IOutboundCallLogger logger)
    {
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // Read before sending: an automatic redirect replaces request.RequestUri.
        var uri = request.RequestUri;
        var started = Stopwatch.GetTimestamp();
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (Exception ex)
        {
            SafeLog(request, uri, started, null, ex, cancellationToken);
            throw;
        }

        SafeLog(request, uri, started, response, null, cancellationToken);
        return response;
    }

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri;
        var started = Stopwatch.GetTimestamp();
        HttpResponseMessage response;
        try
        {
            response = base.Send(request, cancellationToken);
        }
        catch (Exception ex)
        {
            SafeLog(request, uri, started, null, ex, cancellationToken);
            throw;
        }

        SafeLog(request, uri, started, response, null, cancellationToken);
        return response;
    }

    // Must not throw. HttpClient.Timeout cancels the same token, so it is logged as Cancelled.
    private void SafeLog(HttpRequestMessage request, Uri? uri, long started, HttpResponseMessage? response,
        Exception? error, CancellationToken cancellationToken)
    {
        try
        {
            var duration = Stopwatch.GetElapsedTime(started);
            int? status = response is null ? null : (int)response.StatusCode;
            var outcome = status is < 400 ? OutboundOutcome.Success
                : error is OperationCanceledException && cancellationToken.IsCancellationRequested
                    ? OutboundOutcome.Cancelled
                    : OutboundOutcome.Failure;

            // Built from the parts so that user info is dropped.
            var target = $"{uri!.Scheme}://{uri.Host}:{uri.Port}";
            var operation = $"{request.Method.Method} {uri.AbsolutePath}";

            _logger.Log(new OutboundCall("http", target, operation, duration, outcome,
                status, error?.GetType().Name));
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("OutboundHttpLoggingHandler", ex);
        }
    }
}

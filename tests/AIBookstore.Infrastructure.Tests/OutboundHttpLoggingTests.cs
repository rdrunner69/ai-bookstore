using System.Net;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

// Issue #16: design tests T30-T34. No network: every client uses a stub primary handler.
public class OutboundHttpLoggingTests
{
    private const string Marker = "MARKER-9c1e";
    private const string Url = "http://user:" + Marker + "@stub.test:8080/items?sig=" + Marker + "#" + Marker;

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<CancellationToken, HttpResponseMessage> _respond;

        public StubHandler(Func<CancellationToken, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(_respond(ct));
    }

    // Sends every request twice and returns the second response.
    private sealed class RetryOnceHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            (await base.SendAsync(request, ct)).Dispose();
            return await base.SendAsync(request, ct);
        }
    }

    private static ServiceProvider Build(CollectingSink sink,
        Func<CancellationToken, HttpResponseMessage> respond,
        Action<IServiceCollection>? extraServices = null,
        Action<IHttpClientBuilder>? client = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:Mode"] = "Debug" })
            .Build();
        var services = new ServiceCollection().AddAppLogging(config, sink);
        extraServices?.Invoke(services);
        var builder = services.AddHttpClient("stub")
            .ConfigurePrimaryHttpMessageHandler(() => new StubHandler(respond));
        client?.Invoke(builder);
        return services.BuildServiceProvider();
    }

    private static async Task<HttpResponseMessage> Send(ServiceProvider sp, CancellationToken ct = default)
    {
        using var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("stub");
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Marker);
        return await http.SendAsync(request, ct);
    }

    private static List<LogEvent> Outbound(CollectingSink sink) =>
        sink.Events.Where(e => Source(e) == "AIBookstore.Outbound").ToList();

    private static string Source(LogEvent e) =>
        e.Properties.TryGetValue("SourceContext", out var s) ? s.ToString().Trim('"') : "";

    private static object? Value(LogEvent e, string name) => ((ScalarValue)e.Properties[name]).Value;

    private static void AssertEvent(LogEvent e, string outcome, LogEventLevel level, int? status, string? errorType)
    {
        Assert.Equal("http", Value(e, "Kind"));
        Assert.Equal("http://stub.test:8080", Value(e, "Target"));
        Assert.Equal("GET /items", Value(e, "Operation"));
        Assert.Equal(outcome, e.Properties["Outcome"].ToString());
        Assert.Equal(level, e.Level);
        Assert.Equal(status, (int?)Value(e, "StatusCode"));
        Assert.Equal(errorType, (string?)Value(e, "ErrorType"));
        Assert.True((double)Value(e, "DurationMs")! >= 0);
    }

    // No query string, fragment, user info, header or exception message in any event.
    private static void AssertNoMarker(CollectingSink sink)
    {
        foreach (var e in sink.Events)
        {
            Assert.DoesNotContain(Marker, e.RenderMessage());
            Assert.DoesNotContain(Marker, string.Join(";", e.Properties.Values));
            Assert.DoesNotContain(Marker, e.Exception?.ToString() ?? "");
        }
    }

    // T30
    [Fact]
    public async Task Get_Status200_LogsExactlyOneOutboundEventAndNoSystemNetHttpEvent()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, _ => new HttpResponseMessage(HttpStatusCode.OK));

        using var response = await Send(sp);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var e = Assert.Single(Outbound(sink));
        AssertEvent(e, "Success", LogEventLevel.Information, 200, null);
        Assert.DoesNotContain(sink.Events, x => Source(x).StartsWith("System.Net.Http"));
        AssertNoMarker(sink);
    }

    // T31
    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Get_ErrorStatus_LogsFailureWithStatusCode(HttpStatusCode status)
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, _ => new HttpResponseMessage(status));

        using var response = await Send(sp);

        Assert.Equal(status, response.StatusCode);
        var e = Assert.Single(Outbound(sink));
        AssertEvent(e, "Failure", LogEventLevel.Warning, (int)status, null);
        AssertNoMarker(sink);
    }

    // T32
    [Fact]
    public async Task Get_HandlerThrows_LogsFailureWithoutMessageAndRethrowsSameInstance()
    {
        var sink = new CollectingSink();
        var boom = new HttpRequestException("failed for " + Url);
        using var sp = Build(sink, _ => throw boom);

        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => Send(sp));

        Assert.Same(boom, thrown);
        var e = Assert.Single(Outbound(sink));
        AssertEvent(e, "Failure", LogEventLevel.Error, null, "HttpRequestException");
        AssertNoMarker(sink);
    }

    // T32: a timeout raised below the logging handler; the caller's token is not cancelled.
    [Fact]
    public async Task Get_Timeout_LogsFailure()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, _ => throw new TaskCanceledException(Marker, new TimeoutException(Marker)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Send(sp));

        var e = Assert.Single(Outbound(sink));
        AssertEvent(e, "Failure", LogEventLevel.Error, null, "TaskCanceledException");
        AssertNoMarker(sink);
    }

    // T32
    [Fact]
    public async Task Get_CallerCancels_LogsCancelled()
    {
        var sink = new CollectingSink();
        using var cts = new CancellationTokenSource();
        using var sp = Build(sink, token =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Send(sp, cts.Token));

        var e = Assert.Single(Outbound(sink));
        AssertEvent(e, "Cancelled", LogEventLevel.Warning, null, "OperationCanceledException");
        AssertNoMarker(sink);
    }

    // T33
    [Fact]
    public async Task Get_WithRetryHandler_LogsOneEventPerAttempt()
    {
        var sink = new CollectingSink();
        var attempts = 0;
        using var sp = Build(sink,
            _ => new HttpResponseMessage(++attempts == 1 ? HttpStatusCode.InternalServerError : HttpStatusCode.OK),
            client: b => b.AddHttpMessageHandler(() => new RetryOnceHandler()));

        using var response = await Send(sp);

        Assert.Equal(2, attempts);
        var events = Outbound(sink);
        Assert.Equal(2, events.Count);
        AssertEvent(events[0], "Failure", LogEventLevel.Warning, 500, null);
        AssertEvent(events[1], "Success", LogEventLevel.Information, 200, null);
        AssertNoMarker(sink);
    }

    // T34
    [Fact]
    public async Task AddOutboundLogging_CalledTwice_LogsOneEventPerRequest()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink, _ => new HttpResponseMessage(HttpStatusCode.OK),
            extraServices: s => s.AddOutboundLogging().AddOutboundLogging());

        using var response = await Send(sp);

        var e = Assert.Single(Outbound(sink));
        AssertEvent(e, "Success", LogEventLevel.Information, 200, null);
        AssertNoMarker(sink);
    }
}

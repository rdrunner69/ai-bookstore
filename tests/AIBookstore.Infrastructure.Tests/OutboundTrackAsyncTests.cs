using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

// Issue #16: design tests T28-T29
public class OutboundTrackAsyncTests
{
    private const string Marker = "MARKER-7f3a";

    private static ServiceProvider Build(CollectingSink sink)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:Mode"] = "Debug" })
            .Build();
        return new ServiceCollection().AddAppLogging(config, sink).BuildServiceProvider();
    }

    private static LogEvent SingleOutbound(CollectingSink sink) =>
        Assert.Single(sink.Events, e =>
            e.Properties.TryGetValue("SourceContext", out var s) && s.ToString() == "\"AIBookstore.Outbound\"");

    private static object? Value(LogEvent e, string name) => ((ScalarValue)e.Properties[name]).Value;

    private static void AssertNoMarker(CollectingSink sink)
    {
        foreach (var e in sink.Events)
        {
            Assert.DoesNotContain(Marker, e.RenderMessage());
            Assert.DoesNotContain(Marker, string.Join(";", e.Properties.Values));
            Assert.DoesNotContain(Marker, e.Exception?.ToString() ?? "");
        }
    }

    // T28
    [Fact]
    public async Task TrackAsync_Success_ReturnsResultAndLogsOnce()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink);
        var logger = sp.GetRequiredService<IOutboundCallLogger>();

        var result = await logger.TrackAsync("smtp", "SEND", _ => Task.FromResult(42));

        Assert.Equal(42, result);
        var e = SingleOutbound(sink);
        Assert.Equal(LogEventLevel.Information, e.Level);
        Assert.Equal("sdk", Value(e, "Kind"));
        Assert.Equal("smtp", Value(e, "Target"));
        Assert.Equal("SEND", Value(e, "Operation"));
        Assert.Equal(OutboundOutcome.Success.ToString(), e.Properties["Outcome"].ToString());
        Assert.True((double)Value(e, "DurationMs")! >= 0);
        Assert.Null(Value(e, "ErrorType"));
    }

    // T29
    [Fact]
    public async Task TrackAsync_ActionThrows_LogsFailureWithoutMessageAndRethrowsSameInstance()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink);
        var logger = sp.GetRequiredService<IOutboundCallLogger>();
        var boom = new InvalidOperationException(Marker);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            logger.TrackAsync("smtp", "SEND", _ => Task.FromException(boom)));

        Assert.Same(boom, thrown);
        var e = SingleOutbound(sink);
        Assert.Equal(LogEventLevel.Error, e.Level);
        Assert.Equal("Failure", e.Properties["Outcome"].ToString());
        Assert.Equal("InvalidOperationException", Value(e, "ErrorType"));
        AssertNoMarker(sink);
    }

    // T29
    [Fact]
    public async Task TrackAsync_CallerCancels_LogsCancelled()
    {
        var sink = new CollectingSink();
        using var sp = Build(sink);
        var logger = sp.GetRequiredService<IOutboundCallLogger>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            logger.TrackAsync("smtp", "SEND", token => Task.FromCanceled(token), cts.Token));

        var e = SingleOutbound(sink);
        Assert.Equal(LogEventLevel.Warning, e.Level);
        Assert.Equal("Cancelled", e.Properties["Outcome"].ToString());
    }
}

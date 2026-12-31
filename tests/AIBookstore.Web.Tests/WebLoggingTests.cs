using System.Net;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace AIBookstore.Web.Tests;

public class WebLoggingTests
{
    private const string Marker = "QUERYMARKER7f3a9c";
    private const string RequestSource = "Serilog.AspNetCore.RequestLoggingMiddleware";

    private static string? Source(LogEvent e) =>
        e.Properties.TryGetValue("SourceContext", out var v) && v is ScalarValue s ? s.Value as string : null;

    private static string Dump(LogEvent e) => string.Join(" | ",
        new[] { e.MessageTemplate.Text, e.RenderMessage(), e.Exception?.ToString() ?? "" }
            .Concat(e.Properties.Select(p => $"{p.Key}={p.Value}")));

    // T39
    [Fact]
    public async Task GetRoot_DebugModeWithQueryMarker_Returns200AndNoEventContainsMarker()
    {
        using var host = WebTestHost.Start("Debug");

        var response = await host.Client.GetAsync($"/?token={Marker}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = host.Sink.Events;
        // Without a captured request event the marker check below would prove nothing.
        Assert.Single(events, e => Source(e) == RequestSource);
        Assert.DoesNotContain(events, e => Dump(e).Contains(Marker, StringComparison.OrdinalIgnoreCase));
    }

    // T40 (Normal; no connection string configured)
    [Fact]
    public async Task GetRoot_NormalModeWithoutConnectionString_LogsOneRequestEvent()
    {
        using var host = WebTestHost.Start("Normal");

        var response = await host.Client.GetAsync($"/?token={Marker}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = host.Sink.Events;
        var request = Assert.Single(events, e => Source(e) == RequestSource);
        Assert.Equal(LogEventLevel.Information, request.Level);
        Assert.Equal("\"/\"", request.Properties["RequestPath"].ToString());
        Assert.Equal("200", request.Properties["StatusCode"].ToString());
        Assert.DoesNotContain(events, e => Dump(e).Contains(Marker, StringComparison.OrdinalIgnoreCase));
    }

    // T40 (Low; no connection string configured)
    [Fact]
    public async Task GetRoot_LowModeWithoutConnectionString_LogsNoRequestEvent()
    {
        using var host = WebTestHost.Start("Low");

        var response = await host.Client.GetAsync($"/?token={Marker}");
        // Probe: proves the sink is wired, so the absence of a request event means something.
        var factory = (ILoggerFactory)host.Services.GetService(typeof(ILoggerFactory))!;
        factory.CreateLogger("Probe").LogWarning("probe-warning");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = host.Sink.Events;
        Assert.Single(events, e => e.MessageTemplate.Text == "probe-warning");
        Assert.DoesNotContain(events, e => Source(e) == RequestSource);
        Assert.DoesNotContain(events, e => Dump(e).Contains(Marker, StringComparison.OrdinalIgnoreCase));
    }
}

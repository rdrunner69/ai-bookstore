using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace AIBookstore.Web.Tests;

public sealed class CollectingSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyList<LogEvent> Events => _events.ToArray();

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
}

/// <summary>
/// Runs the real Web entry point. The sink is injected through DI (design section 5:
/// output ?? sp.GetService&lt;ILogEventSink&gt;() ?? CreateOutputSink(config)).
/// </summary>
public sealed class WebTestHost : IDisposable
{
    private readonly IDisposable _factory;
    private readonly Func<WebApplicationFactoryClientOptions, HttpClient> _createClient;

    private WebTestHost(
        IDisposable factory,
        Func<WebApplicationFactoryClientOptions, HttpClient> createClient,
        HttpClient client,
        IServiceProvider services,
        CollectingSink sink)
    {
        _factory = factory;
        _createClient = createClient;
        Client = client;
        Services = services;
        Sink = sink;
    }

    public HttpClient Client { get; }
    public IServiceProvider Services { get; }
    public CollectingSink Sink { get; }

    /// <summary>A client that shows redirects instead of following them. Keeps its own cookies.</summary>
    public HttpClient CreateNoRedirectClient() =>
        _createClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>A client on the given origin that shows redirects instead of following them.</summary>
    public HttpClient CreateClientFor(string baseAddress) =>
        _createClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(baseAddress),
            AllowAutoRedirect = false
        });

    public static WebTestHost Start(string mode, Action<IWebHostBuilder>? configure = null)
    {
        // Program is internal until the design's `public partial class Program { }` exists,
        // so the generic argument is supplied by reflection. Works before and after.
        var entryPoint = Assembly.Load("AIBookstore.Web").EntryPoint!.DeclaringType!;
        var create = typeof(WebTestHost)
            .GetMethod(nameof(Create), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(entryPoint);
        return (WebTestHost)create.Invoke(null, new object?[] { mode, configure })!;
    }

    private static WebTestHost Create<TEntryPoint>(string mode, Action<IWebHostBuilder>? configure) where TEntryPoint : class
    {
        var sink = new CollectingSink();
        var factory = new WebApplicationFactory<TEntryPoint>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Logging:Mode", mode);
            builder.UseSetting("Logging:File:Enabled", "false");
            builder.UseSetting("ConnectionStrings:Default", "");
            builder.ConfigureTestServices(s => s.AddSingleton<ILogEventSink>(sink));
            configure?.Invoke(builder);
        });
        var client = factory.CreateClient();
        return new WebTestHost(factory, factory.CreateClient, client, factory.Services, sink);
    }

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
    }
}

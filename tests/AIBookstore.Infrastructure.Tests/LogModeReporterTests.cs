using System;
using System.Collections.Generic;
using System.Linq;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class LogModeReporterTests
{
    // Issue #12
    [Theory]
    [InlineData("loud", 1)]
    [InlineData("", 0)]
    public void AddAppLogging_UnknownMode_HostedReporterWarnsOnce(string mode, int expectedWarnings)
    {
        // Arrange
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Mode"] = mode
            })
            .Build();

        var sink = new CollectingSink();
        
        // Act
        services.AddAppLogging(config, sink);
        var provider = services.BuildServiceProvider();
        
        // Start all hosted services to trigger the logging
        foreach (var hostedService in provider.GetServices<IHostedService>())
        {
            hostedService.StartAsync(default).Wait();
        }

        // Assert
        var warningEvents = sink.Events.Where(e => e.Level == LogEventLevel.Warning).ToList();
        var informationEvents = sink.Events.Where(e => e.Level == LogEventLevel.Information).ToList();
        
        Assert.Equal(expectedWarnings, warningEvents.Count);
        Assert.True(informationEvents.Any(), "There should be at least one Information event");
        
        if (expectedWarnings > 0)
        {
            Assert.Contains(warningEvents, e => e.MessageTemplate.Text.Contains("Unknown Logging:Mode"));
        }
    }
}
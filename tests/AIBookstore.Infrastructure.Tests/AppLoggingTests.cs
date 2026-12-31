using System;
using System.Collections.Generic;
using System.Linq;
using AIBookstore.Application.Logging;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class AppLoggingTests
{
    // Issue #12
    [Fact]
    public void AddAppLogging_WithSink_DeliversAllFiveMethodsWithLevels()
    {
        // Arrange
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Mode"] = "Debug"
            })
            .Build();

        var sink = new CollectingSink();
        
        // Act
        services.AddAppLogging(config, sink);
        var provider = services.BuildServiceProvider();
        var logService = provider.GetService<ILogService<AppLoggingTests>>();
        
        // Assert - We need to call the logging methods on the service
        logService!.Trace("Trace message");
        logService!.Debug("Debug message");
        logService!.Info("Info message");
        logService!.Warning("Warning message");
        logService!.Error(new Exception("boom"), "Error message");
        
        // Verify that we got exactly 5 events in the correct order
        Assert.Equal(5, sink.Events.Count);
        Assert.Equal(LogEventLevel.Verbose, sink.Events[0].Level);
        Assert.Equal(LogEventLevel.Debug, sink.Events[1].Level);
        Assert.Equal(LogEventLevel.Information, sink.Events[2].Level);
        Assert.Equal(LogEventLevel.Warning, sink.Events[3].Level);
        Assert.Equal(LogEventLevel.Error, sink.Events[4].Level);
        
        // Verify the last event is sanitized: type kept, exception and its message dropped (#17)
        var error = sink.Events[4];
        Assert.Null(error.Exception);
        Assert.True(error.Properties.ContainsKey("ExceptionDetail"), "ExceptionDetail property is missing");
        Assert.Contains("System.Exception", error.Properties["ExceptionDetail"].ToString());
        Assert.DoesNotContain("boom", error.RenderMessage());
        Assert.All(error.Properties.Values, value => Assert.DoesNotContain("boom", value.ToString()));
    }
}

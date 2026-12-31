using System;
using System.IO;
using AIBookstore.Application.Logging;
using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

[Collection("LoggingFailSafe")]
public class LoggingNeverThrowsTests
{
    // Issue #13
    [Fact]
    public void AllMethods_SinkThrows_DoNotThrow()
    {
        // Arrange
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Mode"] = "Debug"
            })
            .Build();

        var sink = new ThrowingSink();
        
        // Act
        services.AddAppLogging(config, sink);
        var provider = services.BuildServiceProvider();
        var logService = provider.GetService<ILogService<LoggingNeverThrowsTests>>();
        
        // Assert - All logging methods should not throw even though the sink throws
        var exception = Record.Exception(() =>
        {
            logService!.Trace("Trace message");
            logService!.Debug("Debug message");
            logService!.Info("Info message");
            logService!.Warning("Warning message");
            logService!.Error(new Exception("boom"), "Error message");
        });
        
        Assert.Null(exception);
        Assert.Equal(5, sink.EmitCallCount);
    }

    // Issue #13
    [Fact]
    public void Info_ArgumentToStringThrows_DoesNotThrow()
    {
        // Arrange
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Mode"] = "Debug"
            })
            .Build();

        var sink = new RenderingSink();
        
        // Act
        services.AddAppLogging(config, sink);
        var provider = services.BuildServiceProvider();
        var logService = provider.GetService<ILogService<LoggingNeverThrowsTests>>();
        
        // Assert - Logging with an argument whose ToString throws should not throw
        var exception = Record.Exception(() =>
        {
            logService!.Info("Message with argument: {arg}", new ThrowingArgument());
        });
        
        Assert.Null(exception);
    }

    private class ThrowingSink : ILogEventSink
    {
        public int EmitCallCount { get; private set; } = 0;
        
        public void Emit(LogEvent logEvent)
        {
            EmitCallCount++;
            throw new IOException("Sink threw IOException");
        }
    }

    private class RenderingSink : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            // Just render the message to test argument rendering
            var message = logEvent.RenderMessage();
        }
    }

    private class ThrowingArgument
    {
        public override string ToString()
        {
            throw new InvalidOperationException("ToString threw");
        }
    }
}
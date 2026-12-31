using System;
using System.Collections.Generic;
using System.Linq;
using AIBookstore.Infrastructure.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class LogModeTests
{
    [Theory]
    // Issue #12: build a logger with LoggingSetup.Configure(new LoggerConfiguration(), mode, sink).CreateLogger(), 
    // write one event at each of Verbose, Debug, Information, Warning, and assert exactly which levels arrive.
    [InlineData(LogMode.Debug)]
    [InlineData(LogMode.Verbose)]
    [InlineData(LogMode.Normal)]
    [InlineData(LogMode.Low)]
    public void Configure_Mode_PassesOnlyItsLevels(LogMode mode)
    {
        var sink = new CollectingSink();
        var loggerConfig = new LoggerConfiguration();
        var logger = LoggingSetup.Configure(loggerConfig, mode, sink).CreateLogger();

        // Write one event at each of Verbose, Debug, Information, Warning
        logger.Verbose("Verbose message");
        logger.Debug("Debug message");
        logger.Information("Information message");
        logger.Warning("Warning message");

        // Assert exactly which levels arrive
        var events = sink.Events;
        switch (mode)
        {
            case LogMode.Debug:
                Assert.Equal(4, events.Count);
                Assert.Contains(events, e => e.Level == LogEventLevel.Verbose);
                Assert.Contains(events, e => e.Level == LogEventLevel.Debug);
                Assert.Contains(events, e => e.Level == LogEventLevel.Information);
                Assert.Contains(events, e => e.Level == LogEventLevel.Warning);
                break;
            case LogMode.Verbose:
                Assert.Equal(3, events.Count);
                Assert.Contains(events, e => e.Level == LogEventLevel.Debug);
                Assert.Contains(events, e => e.Level == LogEventLevel.Information);
                Assert.Contains(events, e => e.Level == LogEventLevel.Warning);
                break;
            case LogMode.Normal:
                Assert.Equal(2, events.Count);
                Assert.Contains(events, e => e.Level == LogEventLevel.Information);
                Assert.Contains(events, e => e.Level == LogEventLevel.Warning);
                break;
            case LogMode.Low:
                Assert.Single(events);
                Assert.Contains(events, e => e.Level == LogEventLevel.Warning);
                break;
        }
    }
}

public class CollectingSink : ILogEventSink
{
    public List<LogEvent> Events { get; } = new();

    public void Emit(LogEvent logEvent)
    {
        Events.Add(logEvent);
    }
}
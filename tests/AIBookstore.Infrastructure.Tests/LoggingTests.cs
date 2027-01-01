using AIBookstore.Infrastructure.Logging;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

public class LoggingTests
{
    // Hand-written fake: ILogger.Log<TState> is generic, so it must react to every TState.
    private sealed class FakeLogger : ILogger<LoggingTests>
    {
        private readonly bool _throwOnLog;
        public FakeLogger(bool throwOnLog) => _throwOnLog = throwOnLog;
        public int Calls { get; private set; }
        public string? LastMessage { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Calls++;
            if (_throwOnLog) throw new InvalidOperationException("sink failed");
            LastMessage = formatter(state, exception);
        }
    }

    // T14
    [Theory]
    [InlineData("debug", LogMode.Debug)]
    [InlineData(" Verbose ", LogMode.Verbose)]
    [InlineData("NORMAL", LogMode.Normal)]
    [InlineData("low", LogMode.Low)]
    public void ParseMode_KnownValue_ReturnsMatchingMode(string value, LogMode expected)
    {
        var result = LoggingSetup.ParseMode(value, out var recognised);

        Assert.Equal(expected, result);
        Assert.True(recognised);
    }

    // T15
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void ParseMode_MissingValue_ReturnsNormalAndRecognised(string? value)
    {
        var result = LoggingSetup.ParseMode(value, out var recognised);

        Assert.Equal(LogMode.Normal, result);
        Assert.True(recognised);
    }

    // T15
    [Theory]
    [InlineData("loud")]
    [InlineData("0")]
    public void ParseMode_UnknownValue_ReturnsNormalAndNotRecognised(string value)
    {
        var result = LoggingSetup.ParseMode(value, out var recognised);

        Assert.Equal(LogMode.Normal, result);
        Assert.False(recognised);
    }

    // T42
    [Fact]
    public void LogService_LoggerThrows_DoesNotThrow()
    {
        var logger = new FakeLogger(throwOnLog: true);
        var service = new LogService<LoggingTests>(logger);

        var thrown = Record.Exception(() =>
        {
            service.Trace("message");
            service.Debug("message");
            service.Info("message");
            service.Warning("message");
            service.Error(new Exception("boom"), "message");
        });

        Assert.Null(thrown);
        Assert.Equal(5, logger.Calls);
    }

    // T47
    [Fact]
    public void LogService_BadMessageTemplate_DoesNotThrow()
    {
        var logger = new FakeLogger(throwOnLog: false);
        var service = new LogService<LoggingTests>(logger);

        var thrown = Record.Exception(() =>
        {
            service.Info("{");
            service.Info("{A} {B}", "one");
            service.Info("{A}", "one", "two");
        });

        Assert.Null(thrown);
        Assert.Equal(3, logger.Calls);
    }

    // Issue #10
    [Fact]
    public void LogService_TemplateWithArguments_LogsSubstitutedValues()
    {
        var logger = new FakeLogger(throwOnLog: false);
        var service = new LogService<LoggingTests>(logger);

        service.Info("Story {Id} saved as {Title}", 7, "Heidi");

        Assert.Equal("Story 7 saved as Heidi", logger.LastMessage);
    }
}

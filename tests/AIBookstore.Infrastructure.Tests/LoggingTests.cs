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

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Calls++;
            if (_throwOnLog) throw new InvalidOperationException("sink failed");
            formatter(state, exception);
        }
    }

    [Theory]
    [InlineData("debug", LogMode.Debug)]
    [InlineData(" Verbose ", LogMode.Verbose)]
    [InlineData("NORMAL", LogMode.Normal)]
    [InlineData("low", LogMode.Low)]
    public void T14_ParseMode_RecognisedValue(string value, LogMode expected)
    {
        var result = LoggingSetup.ParseMode(value, out var recognised);

        Assert.Equal(expected, result);
        Assert.True(recognised);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void T15_ParseMode_MissingValue_IsNormalAndRecognised(string? value)
    {
        var result = LoggingSetup.ParseMode(value, out var recognised);

        Assert.Equal(LogMode.Normal, result);
        Assert.True(recognised);
    }

    [Theory]
    [InlineData("loud")]
    [InlineData("0")]
    public void T15_ParseMode_UnknownValue_IsNormalAndNotRecognised(string value)
    {
        var result = LoggingSetup.ParseMode(value, out var recognised);

        Assert.Equal(LogMode.Normal, result);
        Assert.False(recognised);
    }

    [Fact]
    public void T42_LogService_WhenLoggerThrows_DoesNotThrow()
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

    [Fact]
    public void T47_LogService_WithBadTemplate_DoesNotThrow()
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
}

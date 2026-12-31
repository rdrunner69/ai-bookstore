using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ILogger = Serilog.ILogger;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Extensions.Hosting;
using AIBookstore.Application.Logging;

namespace AIBookstore.Infrastructure.Logging;

public static class LoggingSetup
{
    private static readonly Dictionary<string, LogMode> _names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Debug"] = LogMode.Debug,
        ["Verbose"] = LogMode.Verbose,
        ["Normal"] = LogMode.Normal,
        ["Low"] = LogMode.Low,
    };

    public static LogMode ParseMode(string? value, out bool recognised)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            recognised = true;
            return LogMode.Normal;
        }

        var trimmed = value.Trim();
        if (_names.TryGetValue(trimmed, out var mode))
        {
            recognised = true;
            return mode;
        }

        recognised = false;
        return LogMode.Normal;
    }

    public static LoggerConfiguration Configure(LoggerConfiguration cfg, LogMode mode, ILogEventSink output)
    {
        var level = mode switch
        {
            LogMode.Debug => LogEventLevel.Verbose,
            LogMode.Verbose => LogEventLevel.Debug,
            LogMode.Normal => LogEventLevel.Information,
            LogMode.Low => LogEventLevel.Warning,
            _ => LogEventLevel.Information,
        };

        cfg.MinimumLevel.Is(level);
        cfg.Enrich.FromLogContext();
        cfg.WriteTo.Sink(output);
        cfg.MinimumLevel.Override("AIBookstore.Outbound", LogEventLevel.Verbose);

        return cfg;
    }

    public static ILogEventSink CreateOutputSink(IConfiguration config)
    {
        try
        {
            var loggerConfig = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .WriteTo.Async(a => a.Console(), bufferSize: 10_000, blockWhenFull: false);

            if (bool.TryParse(config["Logging:File:Enabled"], out var fileEnabled) && fileEnabled)
            {
                var filePath = config["Logging:File:Path"];
                if (!string.IsNullOrWhiteSpace(filePath))
                {
                    loggerConfig = loggerConfig.WriteTo.Async(a => a.File(
                        new CompactJsonFormatter(),
                        filePath,
                        rollingInterval: RollingInterval.Day,
                        fileSizeLimitBytes: 50_000_000,
                        rollOnFileSizeLimit: true,
                        retainedFileCountLimit: 14), bufferSize: 10_000, blockWhenFull: false);
                }
            }

            var logger = loggerConfig.CreateLogger();
            return new LoggerSink(logger);
        }
        catch
        {
            return new NoOpSink();
        }
    }

    public static IServiceCollection AddAppLogging(this IServiceCollection services,
        IConfiguration config, ILogEventSink? output = null)
    {
        var rawMode = config["Logging:Mode"];
        var mode = ParseMode(rawMode, out var recognised);
        services.AddLogging();
        services.AddSingleton(typeof(ILogService<>), typeof(LogService<>));
        services.AddSingleton<IHostedService>(sp => new LogModeReporter(
            sp.GetRequiredService<ILogger<LogModeReporter>>(), mode, rawMode, recognised));
        services.AddSerilog((sp, cfg) => Configure(cfg, mode, output ?? sp.GetService<ILogEventSink>() ?? CreateOutputSink(config)),
            preserveStaticLogger: true);
        return services;
    }

    private sealed class LoggerSink : ILogEventSink, IDisposable
    {
        private readonly ILogger _logger;

        public LoggerSink(ILogger logger)
        {
            _logger = logger;
        }

        public void Emit(LogEvent logEvent)
        {
            _logger.Write(logEvent);
        }

        // Flushes the background queues and closes the file.
        public void Dispose() => (_logger as IDisposable)?.Dispose();
    }

    private sealed class NoOpSink : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            // No-op
        }
    }
}
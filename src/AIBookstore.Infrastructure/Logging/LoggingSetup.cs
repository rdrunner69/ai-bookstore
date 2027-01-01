using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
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
        // After the log context, so that pushed properties are masked too.
        cfg.Enrich.With(new RedactionEnricher());
        cfg.Destructure.With(new ExceptionDestructuringPolicy());
        cfg.WriteTo.Sink(new SanitizingSink(output));
        cfg.MinimumLevel.Override("AIBookstore.Outbound", LogEventLevel.Verbose);
        // EF's own events carry SQL text and exception messages; the interceptor replaces them.
        cfg.MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Fatal);
        cfg.MinimumLevel.Override("Microsoft.EntityFrameworkCore.Query", LogEventLevel.Fatal);
        cfg.MinimumLevel.Override("Microsoft.EntityFrameworkCore.Update", LogEventLevel.Fatal);
        cfg.MinimumLevel.Override("System.Net.Http", LogEventLevel.Fatal);
        // Request-start events carry query strings.
        cfg.MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning);

        return cfg;
    }

    public static ILogEventSink CreateOutputSink(IConfiguration config)
    {
        try
        {
            var file = ReadFileSettings(config);
            return BuildSink(file);
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("CreateOutputSink", ex);
        }

        try
        {
            return BuildSink(file: null);
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("CreateOutputSink.Console", ex);
            return new NoOpSink();
        }
    }

    // Null means no file sink. Throws on an invalid value.
    private static FileSettings? ReadFileSettings(IConfiguration config)
    {
        var enabled = config["Logging:File:Enabled"];
        if (enabled is null || !bool.Parse(enabled))
            return null;

        var path = config["Logging:File:Path"] ?? "logs/aibookstore-.log";
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Blank log file path.");

        var count = config["Logging:File:RetainedFileCount"];
        var retained = count is null ? 14 : int.Parse(count);
        if (retained <= 0)
            throw new ArgumentOutOfRangeException(nameof(config), "RetainedFileCount must be positive.");

        // Fails here, not later in the background, if the path is unusable.
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);

        return new FileSettings(path, retained);
    }

    private static ILogEventSink BuildSink(FileSettings? file)
    {
        var loggerConfig = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Async(a => a.Console(), bufferSize: 10_000, blockWhenFull: false);

        if (file is not null)
        {
            loggerConfig = loggerConfig.WriteTo.Async(a => a.File(
                new CompactJsonFormatter(),
                file.Path,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: 50_000_000,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: file.RetainedFileCount), bufferSize: 10_000, blockWhenFull: false);
        }

        return new LoggerSink(loggerConfig.CreateLogger());
    }

    private sealed record FileSettings(string Path, int RetainedFileCount);

    public static IServiceCollection AddAppLogging(this IServiceCollection services,
        IConfiguration config, ILogEventSink? output = null)
    {
        LoggingFailSafe.Enable();

        var rawMode = config["Logging:Mode"];
        var mode = ParseMode(rawMode, out var recognised);
        services.AddOutboundLogging();
        services.AddSingleton<IHostedService>(sp => new LogModeReporter(
            sp.GetRequiredService<ILogger<LogModeReporter>>(), mode, rawMode, recognised));
        services.AddSerilog((sp, cfg) => Configure(cfg, mode, output ?? sp.GetService<ILogEventSink>() ?? CreateOutputSink(config)),
            preserveStaticLogger: true);
        return services;
    }

    public static IServiceCollection AddOutboundLogging(this IServiceCollection services)
    {
        services.AddLogging();
        services.TryAddSingleton(typeof(ILogService<>), typeof(LogService<>));
        services.TryAddSingleton<IOutboundCallLogger, OutboundCallLogger>();
        // The default HttpClient loggers write full URLs, including query strings.
        services.ConfigureHttpClientDefaults(b => b.RemoveAllLoggers());
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IHttpMessageHandlerBuilderFilter, OutboundLoggingFilter>());
        services.TryAddSingleton<OutboundDbInterceptor>();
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
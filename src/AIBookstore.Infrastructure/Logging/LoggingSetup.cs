using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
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
        throw new NotImplementedException();
    }

    public static IServiceCollection AddAppLogging(this IServiceCollection services,
        IConfiguration config, ILogEventSink? output = null)
    {
        var mode = ParseMode(config["Logging:Mode"], out _);
        services.AddLogging();
        services.AddSingleton(typeof(ILogService<>), typeof(LogService<>));
        services.AddSerilog((sp, cfg) => Configure(cfg, mode, output ?? sp.GetService<ILogEventSink>() ?? CreateOutputSink(config)),
            preserveStaticLogger: true);
        return services;
    }
}

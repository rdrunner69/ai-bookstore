using Serilog.Core;
using Serilog.Events;

namespace AIBookstore.Infrastructure.Logging;

// Masks top-level properties with a secret-bearing name (design section 6).
public sealed class RedactionEnricher : ILogEventEnricher
{
    private static readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password", "Secret", "ClientSecret", "ApiKey",
        "Token", "AccessToken", "ConnectionString", "Authorization",
    };

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        try
        {
            foreach (var name in logEvent.Properties.Keys.Where(_denied.Contains).ToList())
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue("***")));
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("RedactionEnricher", ex);
        }
    }
}

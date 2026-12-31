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
}
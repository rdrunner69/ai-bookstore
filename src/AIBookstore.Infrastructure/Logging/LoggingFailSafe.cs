using System.Text.RegularExpressions;
using Serilog.Debugging;

namespace AIBookstore.Infrastructure.Logging;

public static class LoggingFailSafe
{
    private const int MaxSelfLogLength = 200;
    private const long ThrottleMilliseconds = 60_000;

    // An exception type name, or any namespaced name directly followed by ": ".
    private static readonly Regex _typeName = new(
        @"[\w.+`]+Exception\b|(?:\w+\.)+[\w+`]+(?=: )", RegexOptions.Compiled);

    private static readonly object _gate = new();
    private static readonly Dictionary<string, long> _lastReported = new();
    private static TextWriter? _writer;

    // Sets the writer (default Console.Error) and calls SelfLog.Enable with the same guarded writer.
    public static void Enable(TextWriter? writer = null)
    {
        try
        {
            lock (_gate)
            {
                if (writer is not null)
                    _writer = writer;
            }

            SelfLog.Enable(message => Write(Trim(message)));
        }
        catch
        {
            // The fail-safe itself must never throw.
        }
    }

    // "LOGGING FAILURE in {source}: {exception type name}". At most one line per source per 60 s.
    public static void Report(string source, Exception? exception = null)
    {
        try
        {
            var now = Environment.TickCount64;
            lock (_gate)
            {
                if (_lastReported.TryGetValue(source, out var last) && now - last < ThrottleMilliseconds)
                    return;

                _lastReported[source] = now;
            }

            Write(exception is null
                ? $"LOGGING FAILURE in {source}"
                : $"LOGGING FAILURE in {source}: {exception.GetType().Name}");
        }
        catch
        {
            // The fail-safe itself must never throw.
        }
    }

    // Tests only.
    internal static void Reset()
    {
        lock (_gate)
        {
            _writer = null;
            _lastReported.Clear();
        }

        SelfLog.Disable();
    }

    private static void Write(string line)
    {
        try
        {
            lock (_gate)
            {
                (_writer ?? Console.Error).WriteLine(line);
            }
        }
        catch
        {
            // stderr may be closed.
        }
    }

    // First line only, cut after the exception type name (never the message), then to 200 characters.
    private static string Trim(string message)
    {
        var line = message.Split('\r', '\n')[0];

        var match = _typeName.Match(line);
        if (match.Success)
            line = line[..(match.Index + match.Length)];

        return line.Length > MaxSelfLogLength ? line[..MaxSelfLogLength] : line;
    }
}

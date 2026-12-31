namespace AIBookstore.Infrastructure.Logging;

public static class LoggingFailSafe
{
    // Sets the writer (default Console.Error) and calls SelfLog.Enable with the same guarded writer.
    public static void Enable(TextWriter? writer = null) => throw new NotImplementedException();

    // "LOGGING FAILURE in {source}: {exception type name}". At most one line per source per 60 s.
    public static void Report(string source, Exception? exception = null) => throw new NotImplementedException();

    // Tests only.
    internal static void Reset() => throw new NotImplementedException();
}

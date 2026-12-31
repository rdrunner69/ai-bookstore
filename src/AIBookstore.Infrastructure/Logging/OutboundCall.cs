namespace AIBookstore.Infrastructure.Logging;

public record OutboundCall(
    string Kind,        // "db", "http", "sdk"
    string Target,
    string Operation,
    TimeSpan Duration,
    OutboundOutcome Outcome,
    int? StatusCode = null,      // HTTP status or SqlException.Number
    string? ErrorType = null);   // exception type name, never the message

public enum OutboundOutcome { Success, Failure, Cancelled }
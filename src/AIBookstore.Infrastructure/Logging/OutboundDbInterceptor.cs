using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace AIBookstore.Infrastructure.Logging;

// Never logs SQL text, parameter values or exception messages.
public class OutboundDbInterceptor : IDbCommandInterceptor, IDbConnectionInterceptor, IDbTransactionInterceptor
{
    private static readonly Regex _verb = new(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly IOutboundCallLogger _logger;
    private readonly ILogger<OutboundDbInterceptor>? _trace;

    public OutboundDbInterceptor(IOutboundCallLogger logger, ILogger<OutboundDbInterceptor>? trace = null)
    {
        _logger = logger;
        _trace = trace;
    }

    // Commands

    public DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Success);
        return result;
    }

    public ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        DbDataReader result, CancellationToken cancellationToken = default)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Success);
        return ValueTask.FromResult(result);
    }

    public int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Success);
        return result;
    }

    public ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        int result, CancellationToken cancellationToken = default)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Success);
        return ValueTask.FromResult(result);
    }

    public object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Success);
        return result;
    }

    public ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        object? result, CancellationToken cancellationToken = default)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Success);
        return ValueTask.FromResult(result);
    }

    public void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Failure, eventData.Exception);
    }

    public Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Failure, eventData.Exception);
        return Task.CompletedTask;
    }

    public void CommandCanceled(DbCommand command, CommandEndEventData eventData)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Cancelled);
    }

    public Task CommandCanceledAsync(DbCommand command, CommandEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogCommand(command, eventData.Duration, OutboundOutcome.Cancelled);
        return Task.CompletedTask;
    }

    // Connections

    public void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        TraceOpened(connection);
    }

    public Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        TraceOpened(connection);
        return Task.CompletedTask;
    }

    public void ConnectionFailed(DbConnection connection, ConnectionErrorEventData eventData)
    {
        LogCall(() => connection, "CONNECT", eventData.Duration, OutboundOutcome.Failure, eventData.Exception);
    }

    public Task ConnectionFailedAsync(DbConnection connection, ConnectionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogCall(() => connection, "CONNECT", eventData.Duration, OutboundOutcome.Failure, eventData.Exception);
        return Task.CompletedTask;
    }

    // Transactions

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        LogTransaction(transaction, eventData, "COMMIT", eventData.Duration, OutboundOutcome.Success);
    }

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogTransaction(transaction, eventData, "COMMIT", eventData.Duration, OutboundOutcome.Success);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        LogTransaction(transaction, eventData, "ROLLBACK", eventData.Duration, OutboundOutcome.Success);
    }

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogTransaction(transaction, eventData, "ROLLBACK", eventData.Duration, OutboundOutcome.Success);
        return Task.CompletedTask;
    }

    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData)
    {
        LogTransaction(transaction, eventData, "TRANSACTION", eventData.Duration,
            OutboundOutcome.Failure, eventData.Exception);
    }

    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogTransaction(transaction, eventData, "TRANSACTION", eventData.Duration,
            OutboundOutcome.Failure, eventData.Exception);
        return Task.CompletedTask;
    }

    // Helpers: none of them may throw.

    private void LogCommand(DbCommand command, TimeSpan duration, OutboundOutcome outcome, Exception? error = null)
    {
        try
        {
            var match = _verb.Match(command.CommandText);
            var operation = match.Success ? match.Value.ToUpperInvariant() : "SQL";
            LogCall(() => command.Connection, operation, duration, outcome, error);
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("OutboundDbInterceptor", ex);
        }
    }

    // Transaction.Connection is null once the transaction has completed.
    private void LogTransaction(DbTransaction transaction, TransactionEventData eventData, string operation,
        TimeSpan duration, OutboundOutcome outcome, Exception? error = null)
    {
        LogCall(() => transaction.Connection ?? eventData.Context?.Database.GetDbConnection(),
            operation, duration, outcome, error);
    }

    private void LogCall(Func<DbConnection?> connection, string operation, TimeSpan duration,
        OutboundOutcome outcome, Exception? error)
    {
        try
        {
            _logger.Log(new OutboundCall("db", Target(connection()), operation, duration, outcome,
                (error as SqlException)?.Number, error?.GetType().Name));
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("OutboundDbInterceptor", ex);
        }
    }

    private void TraceOpened(DbConnection connection)
    {
        try
        {
            _trace?.LogTrace("Database connection opened {Target}", Target(connection));
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("OutboundDbInterceptor", ex);
        }
    }

    // Never the connection string.
    private static string Target(DbConnection? connection) =>
        connection is null ? "unknown" : $"{connection.DataSource}/{connection.Database}";
}

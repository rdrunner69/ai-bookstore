using System.Text;
using Microsoft.Data.SqlClient;
using Serilog.Core;
using Serilog.Events;

namespace AIBookstore.Infrastructure.Logging;

// Exception messages can contain key values and URLs, so no exception object passes this sink
// (design section 6). On any error the event is dropped, never forwarded as it was.
public sealed class SanitizingSink : ILogEventSink, IDisposable
{
    private const int MaxExceptions = 20;
    private static readonly TimeSpan _disposeTimeout = TimeSpan.FromSeconds(5);
    private readonly ILogEventSink _inner;

    public SanitizingSink(ILogEventSink inner)
    {
        _inner = inner;
    }

    public void Emit(LogEvent logEvent)
    {
        try
        {
            _inner.Emit(Sanitize(logEvent));
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("SanitizingSink", ex);
        }
    }

    // Disposing the inner sink flushes it; a sink that hangs is abandoned after the timeout.
    public void Dispose()
    {
        if (_inner is not IDisposable disposable)
            return;

        try
        {
            var flush = Task.Factory.StartNew(disposable.Dispose, CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (!flush.Wait(_disposeTimeout))
                LoggingFailSafe.Report("SanitizingSink.Dispose", new TimeoutException());
        }
        catch (Exception ex)
        {
            LoggingFailSafe.Report("SanitizingSink.Dispose", ex);
        }
    }

    private static LogEvent Sanitize(LogEvent logEvent)
    {
        var properties = logEvent.Properties
            .Select(p => new LogEventProperty(p.Key, Clean(p.Value)))
            .ToList();

        if (logEvent.Exception is not null)
        {
            properties.RemoveAll(p => p.Name == "ExceptionDetail");
            properties.Add(new LogEventProperty("ExceptionDetail",
                new ScalarValue(Describe(logEvent.Exception))));
        }

        return new LogEvent(logEvent.Timestamp, logEvent.Level, null, logEvent.MessageTemplate,
            properties, logEvent.TraceId ?? default, logEvent.SpanId ?? default);
    }

    // Replaces exception objects held as property values with their type name.
    private static LogEventPropertyValue Clean(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: Exception ex } => new ScalarValue(ex.GetType().Name),
        SequenceValue s => new SequenceValue(s.Elements.Select(Clean)),
        StructureValue s => new StructureValue(
            s.Properties.Select(p => new LogEventProperty(p.Name, Clean(p.Value))), s.TypeTag),
        DictionaryValue d => new DictionaryValue(d.Elements.Select(p =>
            KeyValuePair.Create((ScalarValue)Clean(p.Key), Clean(p.Value)))),
        _ => value,
    };

    // Type name, SQL error number and stack trace of each exception. No Message, Data or ToString().
    private static string Describe(Exception exception)
    {
        var text = new StringBuilder();
        var pending = new Stack<Exception>();
        pending.Push(exception);

        for (var count = 0; count < MaxExceptions && pending.TryPop(out var ex); count++)
        {
            if (count > 0)
                text.Append("\n---> ");

            text.Append(ex.GetType().FullName);
            if (ex is SqlException sql)
                text.Append(" (SqlException.Number ").Append(sql.Number).Append(')');

            var stack = ex.StackTrace;
            if (stack is not null)
                text.Append('\n').Append(stack);

            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.Reverse())
                    pending.Push(inner);
            }
            else if (ex.InnerException is not null)
            {
                pending.Push(ex.InnerException);
            }
        }

        return text.ToString();
    }
}

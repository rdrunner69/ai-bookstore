using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Serilog.Core;
using Serilog.Events;

namespace AIBookstore.Infrastructure.Logging;

// Exceptions logged as ordinary values are reduced to their type name. Serilog turns them into
// ToString() text while capturing, so this has to happen before a sink sees the event.
internal static class ExceptionArguments
{
    private const int MaxDepth = 4;

    public static object?[] Clean(object?[] args) =>
        args.Select(a => Clean(a, 0)).ToArray();

    private static object? Clean(object? value, int depth)
    {
        if (value is Exception ex)
            return ex.GetType().Name;

        // Only materialised collections: a lazy sequence must not be enumerated twice.
        if (depth >= MaxDepth)
            return value;

        if (value is IDictionary map && map.Values.Cast<object?>().Any(v => v is Exception))
        {
            return map.Keys.Cast<object>()
                .ToDictionary(k => k, k => Clean(map[k], depth + 1));
        }

        if (value is ICollection list and not IDictionary && list.Cast<object?>().Any(v => v is Exception))
            return list.Cast<object?>().Select(v => Clean(v, depth + 1)).ToArray();

        return value;
    }
}

// Covers {@...}, including exceptions held by a property of a destructured object.
internal sealed class ExceptionDestructuringPolicy : IDestructuringPolicy
{
    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory,
        [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        result = value is Exception ex ? new ScalarValue(ex.GetType().Name) : null;
        return result is not null;
    }
}

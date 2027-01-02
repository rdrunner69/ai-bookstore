using System.Collections;
using System.Reflection;

namespace StoryTool;

/// <summary>
/// Whether a loaded draft has nothing missing: no null list entry, and no null where the type forbids one.
/// </summary>
internal static class WholeDraft
{
    public static bool Check(object value)
    {
        if (value is string || value.GetType().IsValueType)
        {
            return true;
        }

        if (value is IEnumerable items)
        {
            return items.Cast<object?>().All(item => item is not null && Check(item));
        }

        var nullability = new NullabilityInfoContext();

        // Computed properties have no setter: they are not read, because they assume a whole draft.
        return value.GetType().GetProperties()
            .Where(p => p.CanWrite)
            .All(p => p.GetValue(value) is { } part
                ? Check(part)
                : nullability.Create(p).ReadState == NullabilityState.Nullable);
    }
}

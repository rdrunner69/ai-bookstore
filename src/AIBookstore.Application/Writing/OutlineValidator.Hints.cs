using System.Text.RegularExpressions;

namespace AIBookstore.Application.Writing;

// Ids come from the model: only short, plain ones are repeated to it.
public static partial class OutlineValidator
{
    private const int MaxListedIds = 30;

    private static string Safe(string? id) => id is not null && PlainId().IsMatch(id) ? id : "(unnamed)";

    // When ids exist but none may be repeated, the model is pointed to its own list instead.
    private static string List(IEnumerable<string> ids, string kind)
    {
        var all = ids.ToArray();
        var plain = all.Where(id => id is not null && PlainId().IsMatch(id)).Distinct().Take(MaxListedIds);
        var list = string.Join(", ", plain);
        if (list.Length > 0)
        {
            return list;
        }

        return all.Length == 0 ? "none" : $"an id from your {kind}s list";
    }

    private static string OneOf(IReadOnlyCollection<string> ids, string kind) =>
        ids.Count > 0 && !ids.Any(id => id is not null && PlainId().IsMatch(id))
            ? List(ids, kind)
            : $"one of {List(ids, kind)}";

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,24}\z")]
    private static partial Regex PlainId();
}

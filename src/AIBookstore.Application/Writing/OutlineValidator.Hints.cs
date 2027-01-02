using System.Text.RegularExpressions;

namespace AIBookstore.Application.Writing;

// Ids come from the model: only short, plain ones are repeated to it.
public static partial class OutlineValidator
{
    private const int MaxListedIds = 30;

    private static string Safe(string? id) => id is not null && PlainId().IsMatch(id) ? id : "(unnamed)";

    private static string List(IEnumerable<string> ids)
    {
        var plain = ids.Where(id => id is not null && PlainId().IsMatch(id)).Distinct().Take(MaxListedIds);
        var list = string.Join(", ", plain);
        return list.Length == 0 ? "none" : list;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,24}\z")]
    private static partial Regex PlainId();
}

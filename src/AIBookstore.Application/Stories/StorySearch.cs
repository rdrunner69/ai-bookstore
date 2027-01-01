using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

public static class StoryTags
{
    /// <summary>The theme tags a reader can see and filter by. Other tags are bookkeeping.</summary>
    public static IReadOnlyList<string> Controlled { get; } =
        ["animals", "nature", "adventure", "friendship", "bedtime", "family", "fantasy", "fairy-tale", "humour", "rhyme", "seasons"];
}

public interface IStorySearch
{
    /// <summary>
    /// Stories containing every word of the query, best first: title before tags before text.
    /// An empty query keeps every story, ordered by title.
    /// </summary>
    /// <param name="title">The title as shown to the reader.</param>
    /// <param name="tagLabels">The names of a controlled tag, in every language of the site.</param>
    IReadOnlyList<StoryInfo> Search(
        IEnumerable<StoryInfo> stories,
        string? query,
        Func<StoryInfo, string> title,
        Func<string, IEnumerable<string>> tagLabels);
}

public sealed class StorySearch : IStorySearch
{
    // Folding a whole story text is the costly part; the catalog hands out the same string until the file changes.
    private readonly ConditionalWeakTable<string, string> _texts = new();

    public IReadOnlyList<StoryInfo> Search(
        IEnumerable<StoryInfo> stories,
        string? query,
        Func<StoryInfo, string> title,
        Func<string, IEnumerable<string>> tagLabels)
    {
        var words = Fold(query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var tags = StoryTags.Controlled.ToDictionary(
            tag => tag,
            tag => Fold(string.Join('\n', tagLabels(tag).Prepend(tag))),
            StringComparer.Ordinal);

        return stories
            .Select(story => (Story: story, Title: title(story), Rank: Rank(story, title(story), words, tags)))
            .Where(hit => hit.Rank is not null)
            .OrderBy(hit => hit.Rank)
            .ThenBy(hit => hit.Title, StringComparer.OrdinalIgnoreCase)
            .Select(hit => hit.Story)
            .ToList();
    }

    // The rank of the weakest word, or null if a word is found nowhere.
    private int? Rank(StoryInfo story, string title, string[] words, Dictionary<string, string> tags)
    {
        var rank = 0;
        var foldedTitle = Fold(title);
        foreach (var word in words)
        {
            if (foldedTitle.Contains(word, StringComparison.Ordinal))
            {
                continue;
            }

            if (story.Tags.Any(tag => tags.TryGetValue(tag, out var names) && names.Contains(word, StringComparison.Ordinal)))
            {
                rank = Math.Max(rank, 1);
                continue;
            }

            if (!_texts.GetValue(story.Body, Readable).Contains(word, StringComparison.Ordinal))
            {
                return null;
            }

            rank = 2;
        }

        return rank;
    }

    // Art notes, page breaks and tokens are not part of what a reader sees.
    private static string Readable(string body) =>
        Fold(Regex.Replace(
            string.Join('\n', body.Split('\n').Where(l => !StoryMarkers.IsArtLine(l) && !StoryMarkers.IsPageBreak(l))),
            @"\{[^{}]*\}",
            " "));

    // Lower case without accents; "ä", "ae" and "a" are alike (so are ö and ü), and "ß" is "ss".
    private static string Fold(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant().Replace("ß", "ss").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                plain.Append(c);
            }
        }

        return plain.Replace("ae", "a").Replace("oe", "o").Replace("ue", "u").ToString();
    }
}

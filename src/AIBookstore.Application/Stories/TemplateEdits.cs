using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

// Checks and applies what a model proposed. The model is never trusted.
public static class TemplateEdits
{
    private const string NameToken = "{name}";
    private const int MaxOptionLength = 40;
    private const int MaxOriginalWords = 5;

    private sealed record Language(HashSet<string> Gendered, HashSet<string> Neutral);

    private static readonly Language English = new(
        Words("he she him her his hers himself herself boy girl son daughter brother sister prince princess"),
        Words("they them their theirs themself themselves child kid sibling"));

    private static readonly Language German = new(
        Words("er sie ihn ihm ihr ihre ihren ihrem ihrer ihres sein seine seinen seinem seiner seines "
            + "junge m\u00e4dchen sohn tochter bruder schwester prinz prinzessin"),
        Words("das dem den des kind kindes geschwister"));

    // English "they" takes the plural verb.
    private static readonly Dictionary<string, string> PluralVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["is"] = "are",
        ["was"] = "were",
        ["has"] = "have",
        ["does"] = "do"
    };

    private static readonly Regex WordingToken = new(@"^\{([^{}|]*)\|([^{}|]*)\|([^{}|]*)\}$", RegexOptions.Compiled);
    private static readonly Regex AnyToken = new(@"\{[^{}]*\}", RegexOptions.Compiled);
    private static readonly Regex Word = new(@"[\p{L}\p{M}\p{Nd}]+", RegexOptions.Compiled);
    private static readonly Regex NeuterNoun = new(
        @"\b(M\u00e4dchen|M\u00e4gdlein|Fr\u00e4ulein)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool ContainsWord(string text, string word) => CountWord(text, word) > 0;

    // Reads {"edits":[{offset, original, token, reason}]}. Anything else is refused.
    public static IReadOnlyList<TemplateEdit> ParseAnswer(string answer)
    {
        try
        {
            using var document = JsonDocument.Parse(answer);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("edits", out var array)
                || array.ValueKind != JsonValueKind.Array)
            {
                throw Refused(TemplateProposalReason.InvalidResponse);
            }

            var edits = new List<TemplateEdit>();
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("offset", out var offset)
                    || offset.ValueKind != JsonValueKind.Number
                    || !offset.TryGetInt32(out var position)
                    || Text(item, "original") is not { Length: > 0 } original
                    || Text(item, "token") is not { } token)
                {
                    throw Refused(TemplateProposalReason.InvalidResponse);
                }

                edits.Add(new TemplateEdit(position, original, token, Text(item, "reason") ?? string.Empty));
            }

            return edits;
        }
        catch (JsonException)
        {
            // The parser's message can quote the answer, so it is not passed on.
            throw Refused(TemplateProposalReason.InvalidResponse);
        }
    }

    /// <summary>Returns the body with the edits applied, or refuses all of them.</summary>
    public static string Apply(string body, IReadOnlyList<TemplateEdit> edits, string protagonist, string language)
    {
        var words = For(language);
        foreach (var edit in edits)
        {
            Check(body, edit, protagonist, words);
        }

        var ordered = edits.OrderBy(e => e.Offset).ToList();
        var result = new StringBuilder();
        var position = 0;
        foreach (var edit in ordered)
        {
            if (edit.Offset < position)
            {
                throw Refused(TemplateProposalReason.OverlappingSpans);
            }

            // Everything between the spans is copied from the source unchanged.
            result.Append(body, position, edit.Offset - position).Append(edit.Token);
            position = edit.Offset + edit.Original.Length;
        }

        if (!ordered.Any(e => e.Token == NameToken))
        {
            throw Refused(TemplateProposalReason.NoNameReplaced);
        }

        return result.Append(body, position, body.Length - position).ToString();
    }

    public static IReadOnlyList<TemplateWarning> Warnings(
        string title, string template, string protagonist, string language)
    {
        var rest = AnyToken.Replace(title + "\n" + template, " ");
        var story = string.Join('\n', rest.Split('\n').Where(line => !StoryMarkers.IsArtLine(line)));
        var german = language == "de";
        var warnings = new List<TemplateWarning>();

        void Add(TemplateWarningCode code, int count)
        {
            if (count > 0) warnings.Add(new TemplateWarning(code, count));
        }

        // Art notes count too: they feed the image prompts.
        Add(TemplateWarningCode.NameLeft, CountWord(rest, protagonist));
        var gendered = For(language).Gendered;
        Add(TemplateWarningCode.GenderedWordLeft, Word.Matches(story).Count(m => gendered.Contains(m.Value)));

        if (german)
        {
            Add(TemplateWarningCode.GermanNeutralForm, AnyToken.Matches(template).Count(m => m.Value != NameToken));
            Add(TemplateWarningCode.GenitiveName, CountWord(rest, protagonist + "s"));
            Add(TemplateWarningCode.NeuterReference, NeuterNoun.Matches(story).Count);
        }

        return warnings;
    }

    private static void Check(string body, TemplateEdit edit, string protagonist, Language words)
    {
        var (offset, original, token, _) = edit;
        if (offset < 0 || offset > body.Length - original.Length)
        {
            throw Refused(TemplateProposalReason.OffsetOutOfRange);
        }

        if (string.CompareOrdinal(body, offset, original, 0, original.Length) != 0)
        {
            throw Refused(TemplateProposalReason.OriginalMismatch);
        }

        if (token == NameToken)
        {
            if (original != protagonist) throw Refused(TemplateProposalReason.NotReplaceable);
        }
        else
        {
            CheckWording(original, token, protagonist, words);
        }

        var end = offset + original.Length;
        if ((offset > 0 && IsWordChar(body[offset - 1])) || (end < body.Length && IsWordChar(body[end])))
        {
            throw Refused(TemplateProposalReason.NotAWholeWord);
        }

        var lineStart = offset == 0 ? 0 : body.LastIndexOf('\n', offset - 1) + 1;
        var lineEnd = body.IndexOf('\n', end);
        var lines = body[lineStart..(lineEnd < 0 ? body.Length : lineEnd)];
        if (lines.Split('\n').Any(StoryMarkers.IsArtLine))
        {
            throw Refused(TemplateProposalReason.SpanInArtNote);
        }
    }

    // Three short plain options that only reword gendered words.
    private static void CheckWording(string original, string token, string protagonist, Language words)
    {
        var match = WordingToken.Match(token);
        if (!match.Success)
        {
            throw Refused(TemplateProposalReason.BadToken);
        }

        var options = match.Groups.Values.Skip(1).Select(g => g.Value).ToList();
        if (options.Any(o => string.IsNullOrWhiteSpace(o)
            || o.Length > MaxOptionLength
            || !o.All(c => IsWordChar(c) || c is ' ' or '-' or '\'' or '\u2019')
            || ContainsWord(o, protagonist)))
        {
            throw Refused(TemplateProposalReason.BadToken);
        }

        var source = Word.Matches(original).Select(m => m.Value).ToList();
        var kept = new HashSet<string>(source, StringComparer.OrdinalIgnoreCase);
        foreach (var word in source)
        {
            if (PluralVerbs.TryGetValue(word, out var plural)) kept.Add(plural);
            if (word.EndsWith('s')) kept.Add(word[..^1]);
            if (word.EndsWith("es", StringComparison.Ordinal)) kept.Add(word[..^2]);
        }

        bool Allowed(string word) =>
            words.Gendered.Contains(word) || words.Neutral.Contains(word) || kept.Contains(word);

        if (source.Count > MaxOriginalWords
            || !source.Any(words.Gendered.Contains)
            || !options.All(o => Word.Matches(o).All(m => Allowed(m.Value))))
        {
            throw Refused(TemplateProposalReason.NotReplaceable);
        }
    }

    private static int CountWord(string text, string word)
    {
        var count = 0;
        for (var at = text.IndexOf(word, StringComparison.Ordinal);
             at >= 0;
             at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            var end = at + word.Length;
            if ((at == 0 || !IsWordChar(text[at - 1])) && (end == text.Length || !IsWordChar(text[end])))
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;

    private static Language For(string language) => language == "de" ? German : English;

    private static HashSet<string> Words(string list) =>
        new(list.Split(' '), StringComparer.OrdinalIgnoreCase);

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static TemplateProposalException Refused(TemplateProposalReason reason) => new(reason);
}

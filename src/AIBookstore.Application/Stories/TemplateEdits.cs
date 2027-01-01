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
    private const int MaxEdits = 200;
    private const int MaxContextLength = 200;

    // Stands for protected text, so positions stay the same and nothing can be found there.
    private const char Hidden = '\0';

    private sealed record Span(int Start, int Length, string Token);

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

    // Reads {"edits":[...]} in one of two exact shapes. Anything else is refused.
    //   {"original", "token", "occurrences":"all"}
    //   {"original", "token", "context", "occurrence"?}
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

            if (array.GetArrayLength() > MaxEdits)
            {
                throw Refused(TemplateProposalReason.TooManyEdits);
            }

            return array.EnumerateArray().Select(ParseEdit).ToList();
        }
        catch (JsonException)
        {
            // The parser's message can quote the answer, so it is not passed on.
            throw Refused(TemplateProposalReason.InvalidResponse);
        }
    }

    private static TemplateEdit ParseEdit(JsonElement item)
    {
        var invalid = Refused(TemplateProposalReason.InvalidResponse);
        if (item.ValueKind != JsonValueKind.Object) throw invalid;

        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in item.EnumerateObject())
        {
            if (property.Name is not ("original" or "token" or "occurrences" or "context" or "occurrence")
                || !fields.TryAdd(property.Name, property.Value))
            {
                throw invalid;
            }
        }

        if (Text(item, "original") is not { Length: > 0 } original || Text(item, "token") is not { } token)
        {
            throw invalid;
        }

        if (fields.ContainsKey("occurrences"))
        {
            // The name form: nothing but "all" and the name token.
            return fields.Count == 3 && Text(item, "occurrences") == "all" && token == NameToken
                ? new TemplateEdit(original, token)
                : throw invalid;
        }

        // The name is only ever replaced everywhere, so it has no context.
        if (token == NameToken
            || Text(item, "context") is not { Length: > 0 and <= MaxContextLength } context)
        {
            throw invalid;
        }

        int? occurrence = null;
        if (fields.TryGetValue("occurrence", out var number))
        {
            if (number.ValueKind != JsonValueKind.Number || !number.TryGetInt32(out var value)) throw invalid;
            occurrence = value;
        }

        return new TemplateEdit(original, token, context, occurrence);
    }

    /// <summary>Returns the body with the edits applied, or refuses all of them.</summary>
    public static string Apply(string body, IReadOnlyList<TemplateEdit> edits, string protagonist, string language)
    {
        var words = For(language);
        var story = HideProtectedLines(body);
        var spans = new List<Span>();
        foreach (var edit in edits)
        {
            if (edit.Context is null)
            {
                if (edit.Original != protagonist) throw Refused(TemplateProposalReason.NotReplaceable);
                spans.AddRange(WholeWords(story, edit.Original, 0, story.Length)
                    .Select(at => new Span(at, edit.Original.Length, edit.Token)));
            }
            else
            {
                CheckWording(edit.Original, edit.Token, protagonist, words);
                spans.Add(new Span(Locate(story, edit), edit.Original.Length, edit.Token));
            }
        }

        var result = new StringBuilder();
        var position = 0;
        foreach (var span in spans.OrderBy(s => s.Start))
        {
            if (span.Start < position)
            {
                throw Refused(TemplateProposalReason.OverlappingSpans);
            }

            // Everything between the spans is copied from the source unchanged.
            result.Append(body, position, span.Start - position).Append(span.Token);
            position = span.Start + span.Length;
        }

        if (!spans.Any(s => s.Token == NameToken))
        {
            throw Refused(TemplateProposalReason.NoNameReplaced);
        }

        return result.Append(body, position, body.Length - position).ToString();
    }

    // Art notes and number headings cannot be counted, matched or replaced.
    private static string HideProtectedLines(string body) =>
        string.Join('\n', body.Split('\n').Select(line =>
            StoryMarkers.IsArtLine(line) || StoryMarkers.IsNumberHeading(line)
                ? new string(Hidden, line.Length)
                : line));

    // Where the one word meant by a wording edit starts.
    private static int Locate(string story, TemplateEdit edit)
    {
        var context = edit.Context!;
        var at = context.Contains(Hidden) ? -1 : story.IndexOf(context, StringComparison.Ordinal);
        if (at < 0) throw Refused(TemplateProposalReason.ContextNotFound);
        if (story.IndexOf(context, at + 1, StringComparison.Ordinal) >= 0)
        {
            throw Refused(TemplateProposalReason.AmbiguousContext);
        }

        var found = WholeWords(story, edit.Original, at, at + context.Length).ToList();
        if (found.Count == 0) throw Refused(TemplateProposalReason.OriginalNotInContext);
        if (edit.Occurrence is not { } occurrence)
        {
            return found.Count == 1 ? found[0] : throw Refused(TemplateProposalReason.AmbiguousOccurrence);
        }

        return occurrence >= 1 && occurrence <= found.Count
            ? found[occurrence - 1]
            : throw Refused(TemplateProposalReason.OccurrenceMismatch);
    }

    // Whole-word matches lying between start and end, judged against the whole text.
    private static IEnumerable<int> WholeWords(string text, string word, int start, int end)
    {
        for (var at = text.IndexOf(word, start, StringComparison.Ordinal);
             at >= 0 && at + word.Length <= end;
             at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            var after = at + word.Length;
            if ((at == 0 || !IsWordChar(text[at - 1])) && (after == text.Length || !IsWordChar(text[after])))
            {
                yield return at;
            }
        }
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

    private static int CountWord(string text, string word) => WholeWords(text, word, 0, text.Length).Count();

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

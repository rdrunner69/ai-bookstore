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

    // Start is a position in the flattened story.
    private sealed record Span(int Start, int Length, string Token)
    {
        public bool Overlaps(Span other) => Start < other.Start + other.Length && other.Start < Start + Length;
    }

    // Source maps every position back into the body; Breaks are the spaces that stand for a line break.
    private sealed record FlatStory(string Text, List<int> Source, List<int> Breaks)
    {
        public int BreakCount(int start, int length) => Breaks.Count(at => at >= start && at < start + length);

        public bool HasBreak(int start, int length) => BreakCount(start, length) > 0;
    }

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

    /// <summary>
    /// Returns the body with every good edit applied and the others listed with their reason.
    /// Without one applied name edit the whole answer is refused.
    /// </summary>
    public static TemplateApplication Apply(
        string body, IReadOnlyList<TemplateEdit> edits, string protagonist, string language)
    {
        var words = For(language);
        var story = Flatten(body);
        var spans = new List<Span>();
        var applied = new bool[edits.Count];
        var reasons = new TemplateProposalReason?[edits.Count];
        var named = false;

        // Name edits are placed first, then wording edits in the model's order.
        foreach (var index in Enumerable.Range(0, edits.Count).OrderBy(i => edits[i].Context is null ? 0 : 1))
        {
            var edit = edits[index];
            try
            {
                var found = Find(story, edit, protagonist, words);
                if (found.Any(span => spans.Any(span.Overlaps)))
                {
                    throw Refused(TemplateProposalReason.OverlappingSpans);
                }

                spans.AddRange(found);
                applied[index] = true;
                named |= edit.Context is null && found.Count > 0;
            }
            catch (TemplateProposalException ex)
            {
                reasons[index] = ex.Reason;
            }
        }

        if (!named)
        {
            throw Refused(TemplateProposalReason.NoNameReplaced);
        }

        var result = new StringBuilder();
        var position = 0;
        foreach (var span in spans.OrderBy(s => s.Start))
        {
            // Everything between the spans is copied from the source unchanged.
            var start = story.Source[span.Start];
            result.Append(body, position, start - position).Append(span.Token);
            position = start + span.Length;
        }

        return new TemplateApplication(
            result.Append(body, position, body.Length - position).ToString(),
            edits.Where((_, i) => applied[i]).ToList(),
            edits.Select((edit, i) => (edit, reason: reasons[i]))
                .Where(x => x.reason is not null)
                .Select(x => new SkippedEdit(x.edit, x.reason!.Value))
                .ToList());
    }

    // The words one edit wants to replace.
    private static List<Span> Find(FlatStory story, TemplateEdit edit, string protagonist, Language words)
    {
        if (edit.Context is not null)
        {
            CheckWording(edit.Original, edit.Token, protagonist, words);
            return [new Span(Locate(story, edit), edit.Original.Length, edit.Token)];
        }

        if (edit.Original != protagonist) throw Refused(TemplateProposalReason.NotReplaceable);
        return WholeWords(story.Text, edit.Original, 0, story.Text.Length)
            .Where(at => !story.HasBreak(at, edit.Original.Length))
            .Select(at => new Span(at, edit.Original.Length, edit.Token))
            .ToList();
    }

    // The story as one searchable line. A single break between two story lines reads as a space.
    // Art notes, number headings and blank lines cannot be matched or crossed.
    private static FlatStory Flatten(string body)
    {
        var text = new StringBuilder(body.Length);
        var source = new List<int>(body.Length);
        var breaks = new List<int>();
        var offset = 0;
        var open = false;

        void Add(char c, int at)
        {
            text.Append(c);
            source.Add(at);
        }

        var lines = body.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].EndsWith('\r') ? lines[i][..^1] : lines[i];
            var hidden = StoryMarkers.IsArtLine(line) || StoryMarkers.IsNumberHeading(line);
            var story = !hidden && !string.IsNullOrWhiteSpace(line);
            if (i > 0)
            {
                if (open && story) breaks.Add(text.Length);
                Add(open && story ? ' ' : Hidden, offset - 1);
            }

            for (var at = 0; at < line.Length; at++)
            {
                Add(hidden ? Hidden : line[at], offset + at);
            }

            open = story;
            offset += lines[i].Length + 1;
        }

        return new FlatStory(text.ToString(), source, breaks);
    }

    // Where the one word meant by a wording edit starts.
    private static int Locate(FlatStory story, TemplateEdit edit)
    {
        var context = edit.Context!.Replace("\r\n", " ").Replace('\n', ' ');
        var matches = new List<int>();
        if (!context.Contains(Hidden))
        {
            for (var at = story.Text.IndexOf(context, StringComparison.Ordinal);
                 at >= 0 && matches.Count < 2;
                 at = story.Text.IndexOf(context, at + 1, StringComparison.Ordinal))
            {
                if (story.BreakCount(at, context.Length) <= 1) matches.Add(at);
            }
        }

        if (matches.Count == 0) throw Refused(TemplateProposalReason.ContextNotFound);
        if (matches.Count > 1) throw Refused(TemplateProposalReason.AmbiguousContext);

        // The replaced words themselves stand on one line, so no line break is ever lost.
        var found = WholeWords(story.Text, edit.Original, matches[0], matches[0] + context.Length)
            .Where(at => !story.HasBreak(at, edit.Original.Length))
            .ToList();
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

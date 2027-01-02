using System.Text.RegularExpressions;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Writing;

// The paragraph checks of design 8.2. Faults reject a reply, warnings go to the human reviewer.
// A fault holds a code and numbers only, never story text.
internal static class ParagraphChecks
{
    // LIX above this is hard to read for primary-school books (story-structure.md section 3.1).
    private const int MaxLix = 25;
    private const int LongWordLetters = 6;

    private static readonly Regex GermanPronounOrNoun = new(
        @"\b(er|sie|ihm|ihn|ihr(e|em|en|er|es)?|sein(e|em|en|er|es)?|junge[n]?|mädchen|bub|sohn|tochter|bruder|schwester)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // {name}s or {name}'s, not followed by further letters.
    private static readonly Regex SuffixedName = new(@"\{name\}['’´`]?s(?!\p{L})", RegexOptions.Compiled);

    // German cannot take a suffix or apostrophe on the name token; English genitives are correct.
    public static bool MisusesName(string text, string language) =>
        language == "de" && SuffixedName.IsMatch(text);

    public static IReadOnlyList<string> Faults(StoryDraft draft, string text)
    {
        if (text.Length == 0)
        {
            return ["empty_reply"];
        }

        var faults = new List<string>();
        var request = draft.Request;

        if (text.ReplaceLineEndings("\n").Contains('\n'))
        {
            faults.Add("line_break");
        }

        if (HasMarker(text))
        {
            faults.Add("marker");
        }

        if (text.Replace("{name}", string.Empty).IndexOfAny(['{', '}']) >= 0)
        {
            faults.Add("other_braces");
        }

        if (MisusesName(text, request.Language))
        {
            faults.Add("name_form: write von {name}");
        }

        var words = PageSplitter.CountWords(text);
        var pageLimit = BookPlanner.WordLimit(request.AgeGroup, request.Language);
        if (words > pageLimit)
        {
            faults.Add($"too_long: {words} words, limit {pageLimit}");
        }

        // Hard only above 1.5 times the limit.
        var longest = LongestSentence(text);
        var sentenceLimit = SentenceLimits(request.AgeGroup).Longest;
        if (longest * 2 > sentenceLimit * 3)
        {
            faults.Add($"sentence_too_long: {longest} words, limit {sentenceLimit}");
        }

        if (StoryTranslator.HasForeignScript(text))
        {
            faults.Add("foreign_script");
        }

        if (StoryTranslator.IsWrongLanguage(text, request.Language))
        {
            faults.Add("wrong_language");
        }

        if (draft.Paragraphs.Any(p => string.Equals(p.Text, text, StringComparison.OrdinalIgnoreCase)))
        {
            faults.Add("repeated_paragraph");
        }

        return faults;
    }

    public static IEnumerable<StoryWarningCode> Warnings(StoryRequest request, string text)
    {
        var words = PageSplitter.CountWords(text);
        var (min, max) = ParagraphBand.For(request.AgeGroup, request.Language);
        if (words < min || words > max)
        {
            yield return StoryWarningCode.OutsideAgeBand;
        }

        var sentences = PageSplitter.Sentences(text).ToArray();
        var (mean, longest) = SentenceLimits(request.AgeGroup);
        if (LongestSentence(text) > longest)
        {
            yield return StoryWarningCode.LongSentence;
        }

        if (words > mean * sentences.Length)
        {
            yield return StoryWarningCode.LongMeanSentence;
        }

        if (request.Language != "de")
        {
            yield break;
        }

        if (request.AgeGroup is "preschool" or "class1-4" && Lix(text, sentences.Length) > MaxLix)
        {
            yield return StoryWarningCode.HardToRead;
        }

        if (HasPronounNearName(sentences))
        {
            yield return StoryWarningCode.PronounNearName;
        }
    }

    private static bool HasMarker(string text) =>
        text.Contains("[page]", StringComparison.OrdinalIgnoreCase)
        || text.Contains("[art:", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("---", StringComparison.Ordinal)
        || StoryMarkers.IsNumberHeading(text);

    // story-structure.md section 3.1: mean and longest sentence in words.
    private static (int Mean, int Longest) SentenceLimits(string ageGroup) => ageGroup switch
    {
        "preschool" => (9, 14),
        "class1-4" => (10, 16),
        "age11-14" => (15, 25),
        _ => (18, 35)
    };

    private static int LongestSentence(string text) =>
        PageSplitter.Sentences(text).Select(PageSplitter.CountWords).DefaultIfEmpty().Max();

    // LIX = words per sentence + percentage of words with more than six letters.
    private static double Lix(string text, int sentences)
    {
        var words = Regex.Matches(text, @"\p{L}+");
        return words.Count == 0 || sentences == 0
            ? 0
            : (double)words.Count / sentences + 100d * words.Count(w => w.Length > LongWordLetters) / words.Count;
    }

    // The pronoun may stand in the sentence with {name} or in the one before or after it.
    private static bool HasPronounNearName(string[] sentences) =>
        Enumerable.Range(0, sentences.Length).Any(i =>
            GermanPronounOrNoun.IsMatch(sentences[i])
            && sentences.Skip(Math.Max(0, i - 1)).Take(i == 0 ? 2 : 3).Any(s => s.Contains("{name}")));
}

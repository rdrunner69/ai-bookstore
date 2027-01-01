using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

// Line markers and sentence ends shared by the cleaner, splitter and art note.
internal static class StoryMarkers
{
    // '.', '!' or '?' plus closing quotes, before whitespace. Never inside a {…} token.
    public static readonly Regex SentenceEnd =
        new(@"[.!?][""'\u201C\u201D\u2019\u00BB]*(?=\s|$)(?![^{}]*\})", RegexOptions.Compiled);

    // "12", "12.", "12)"; "12." or "12)" plus a title without sentence punctuation; CHAPTER plus a number.
    private static readonly Regex NumberHeading = new(
        @"^(\d+[.)]?|\d+[.)]\s+[^.!?]*|(?i:chapter)\s+(\d+|[IVXLCDM]+)\b.*)$", RegexOptions.Compiled);

    private static readonly Regex ChapterHeading = new(
        @"^(chapter|kapitel)\s+(\d+|[IVXLCDM]+)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool IsChapterHeading(string line) => ChapterHeading.IsMatch(line.Trim());

    public static bool IsNumberHeading(string line) => NumberHeading.IsMatch(line.Trim());

    public static bool IsArtLine(string line) =>
        line.TrimStart().StartsWith("[art:", StringComparison.OrdinalIgnoreCase);

    public static bool IsPageBreak(string line) =>
        line.Trim().Equals("[page]", StringComparison.OrdinalIgnoreCase);
}

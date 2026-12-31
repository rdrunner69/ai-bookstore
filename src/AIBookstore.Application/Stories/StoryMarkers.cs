using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

// Line markers and sentence ends shared by the cleaner, splitter and art note.
internal static class StoryMarkers
{
    // '.', '!' or '?' plus closing quotes, before whitespace. Never inside a {…} token.
    public static readonly Regex SentenceEnd =
        new(@"[.!?][""'\u201C\u201D\u2019\u00BB]*(?=\s|$)(?![^{}]*\})", RegexOptions.Compiled);

    public static bool IsArtLine(string line) =>
        line.TrimStart().StartsWith("[art:", StringComparison.OrdinalIgnoreCase);

    public static bool IsPageBreak(string line) =>
        line.Trim().Equals("[page]", StringComparison.OrdinalIgnoreCase);
}

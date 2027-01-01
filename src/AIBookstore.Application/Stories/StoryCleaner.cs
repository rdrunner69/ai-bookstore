using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

public sealed record CleanedStory(IReadOnlyList<string> Paragraphs, IReadOnlyList<string> Warnings);

public static class StoryCleaner
{
    public static CleanedStory Clean(string body, string title)
    {
        var lines = body.TrimStart('\uFEFF')
            .ReplaceLineEndings("\n")
            .Split('\n')
            .Select(line => Regex.Replace(line, @"\s+", " ").Trim())
            .SkipWhile(line => line.Length == 0 || IsHeading(line, title));

        var paragraphs = new List<string>();
        var current = new List<string>();

        void Flush()
        {
            if (current.Count > 0)
            {
                paragraphs.Add(string.Join(' ', current));
                current.Clear();
            }
        }

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                Flush();
            }
            else if (StoryMarkers.IsArtLine(line) || StoryMarkers.IsPageBreak(line))
            {
                Flush();
                paragraphs.Add(line);
            }
            else
            {
                current.Add(line);
            }
        }

        Flush();

        var warnings = new List<string>();
        if (body.Contains("Project Gutenberg", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("Text mentions Project Gutenberg.");
        }

        return new CleanedStory(paragraphs, warnings);
    }

    // A story number, a repeated title or a CHAPTER line.
    private static bool IsHeading(string line, string title)
    {
        if (Regex.IsMatch(line, @"^\d+[.)]?$")
            || Regex.IsMatch(line, @"^(?i:chapter) (\d+|[IVXLCDM]+)\b"))
        {
            return true;
        }

        var wanted = Normalise(title);
        if (wanted.Length == 0)
        {
            return false;
        }

        return Normalise(line) == wanted
            || Normalise(Regex.Replace(line, @"^\d+[.)]? ", string.Empty)) == wanted;
    }

    private static string Normalise(string text) =>
        string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}

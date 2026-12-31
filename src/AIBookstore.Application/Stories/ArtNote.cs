using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

public sealed record ArtNoteResult(string Text, string ArtNote);

public static class ArtNote
{
    private const int MaxLength = 200;

    public static ArtNoteResult Extract(string pageText)
    {
        var lines = pageText.ReplaceLineEndings("\n").Split('\n');
        var artLines = lines.Where(StoryMarkers.IsArtLine).ToList();
        if (artLines.Count == 0)
        {
            return new ArtNoteResult(pageText, FirstSentence(pageText));
        }

        if (artLines.Any(line => line.AsSpan().IndexOfAny('{', '}') >= 0))
        {
            throw new StoryFormatException(StoryFormatReason.BraceInArtNote);
        }

        var kept = string.Join('\n', lines.Where(line => !StoryMarkers.IsArtLine(line)));
        var text = Regex.Replace(kept, @"\n{3,}", "\n\n").Trim();

        var note = artLines[0].Trim()["[art:".Length..];
        if (note.EndsWith(']'))
        {
            note = note[..^1];
        }

        note = note.Trim();

        return new ArtNoteResult(text, note.Length > 0 ? note : FirstSentence(text));
    }

    private static string FirstSentence(string text)
    {
        // Tokens are replaced before the cut, so a note never carries a name token.
        var flat = Regex.Replace(Personaliser.Anonymise(text), @"\s+", " ").Trim();
        var end = StoryMarkers.SentenceEnd.Match(flat);
        var sentence = end.Success ? flat[..(end.Index + end.Length)] : flat;
        if (sentence.Length <= MaxLength)
        {
            return sentence;
        }

        var cut = sentence.LastIndexOf(' ', MaxLength);
        return sentence[..(cut > 0 ? cut : MaxLength)].TrimEnd();
    }
}

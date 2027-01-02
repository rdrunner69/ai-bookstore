using System.Text;

namespace AIBookstore.Application.Books;

/// <summary>
/// The drawn cover of a story. Colour and motif follow from the story id alone, so a story looks
/// the same on every page and after every restart (string.GetHashCode would not).
/// </summary>
public sealed record CoverArt(int Palette, int Motif)
{
    /// <summary>Matches the .c0 to .c7 colour classes in _Styles.</summary>
    public const int Palettes = 8;

    /// <summary>The symbols m-0 to m-9 in _Art.</summary>
    public const int Motifs = 10;

    public static CoverArt For(string? storyId)
    {
        // FNV-1a.
        var hash = 2166136261u;
        foreach (var b in Encoding.UTF8.GetBytes(storyId ?? ""))
        {
            hash = unchecked((hash ^ b) * 16777619u);
        }

        return new CoverArt((int)(hash % Palettes), (int)(hash / Palettes % Motifs));
    }

    /// <summary>The picture on a book page: starts with the cover motif and then moves on.</summary>
    public CoverArt ForPage(int number) =>
        new((Palette + number - 1) % Palettes, (Motif + (number - 1) * 3) % Motifs);
}

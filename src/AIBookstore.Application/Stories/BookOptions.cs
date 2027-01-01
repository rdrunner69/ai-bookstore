namespace AIBookstore.Application.Stories;

/// <summary>Which book sizes a story fits (design section 7), estimated with the English page limits.</summary>
public static class BookSizes
{
    // Title, dedication and imprint pages.
    private const int FixedPages = 3;

    public static int WordCount(IEnumerable<string> paragraphs) =>
        paragraphs
            .SelectMany(p => p.Split('\n'))
            .Where(l => !StoryMarkers.IsArtLine(l) && !StoryMarkers.IsPageBreak(l))
            .Sum(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);

    public static IReadOnlyList<int> Fitting(int textPages, string ageGroup)
    {
        int[] sizes = ageGroup == "preschool" ? [16, 32] : [16, 32, 64];
        return sizes.Where(size => Fits(textPages, size - FixedPages)).ToList();
    }

    // Art pages fill at most a third of the slots; text and art must reach two thirds.
    private static bool Fits(int textPages, int slots) =>
        textPages <= slots && (textPages + slots / 3) * 3 >= slots * 2;
}

/// <summary>What may be chosen for a book. Only closed choices; the name is the one free text.</summary>
public sealed record BookOptions(
    bool NameAndWording,
    IReadOnlyList<int> PageCounts,
    bool LargePrint)
{
    public static IReadOnlyList<string> CoverThemes { get; } = ["forest", "space", "ocean", "castle", "meadow"];

    public static IReadOnlyList<string> Dedications { get; } = ["love", "adventure", "dream"];

    // Companion and favourite colour need a template token that does not exist yet, so neither is offered.
    public static BookOptions For(string ageGroup, bool isTemplate, IReadOnlyList<int> pageCounts) =>
        new(isTemplate, pageCounts, ageGroup is "preschool" or "class1-4");
}

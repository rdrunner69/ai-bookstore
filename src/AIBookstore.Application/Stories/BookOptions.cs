using AIBookstore.Application.Books;

namespace AIBookstore.Application.Stories;

/// <summary>Which book sizes a story fits (design section 7).</summary>
public static class BookSizes
{
    // Title, dedication and imprint pages.
    internal const int FixedPages = 3;

    public static int WordCount(IEnumerable<string> paragraphs) =>
        paragraphs
            .SelectMany(p => p.Split('\n'))
            .Where(l => !StoryMarkers.IsArtLine(l) && !StoryMarkers.IsPageBreak(l))
            .Sum(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);

    internal static int[] Allowed(string ageGroup) => ageGroup == "preschool" ? [16, 32] : [16, 32, 64];

    /// <summary>The most text pages any book for the age group holds.</summary>
    public static int MaxTextPages(string ageGroup) => Allowed(ageGroup)[^1] - FixedPages;

    /// <summary>The sizes the planner can actually lay this story out in.</summary>
    public static IReadOnlyList<int> Fitting(
        IReadOnlyList<string> paragraphs, string ageGroup, string language) =>
        Allowed(ageGroup)
            .Where(size => BookPlanner.Plan(paragraphs, ageGroup, language, size).Rejection is null)
            .ToList();

    /// <summary>
    /// The size of a library story's book: the smallest the planner accepts, null if none does.
    /// Pass the story as written, never personalised, so that every child gets the same size.
    /// </summary>
    public static int? Automatic(IReadOnlyList<string> paragraphs, string ageGroup, string language) =>
        Fitting(paragraphs, ageGroup, language).Select(size => (int?)size).FirstOrDefault();

    /// <summary>
    /// A first estimate from the number of text pages alone: never narrower than the planner, which
    /// also counts words. Use the overload with the story to offer sizes.
    /// </summary>
    public static IReadOnlyList<int> Fitting(int textPages, string ageGroup) =>
        Allowed(ageGroup)
            .Where(size => textPages <= size - FixedPages && textPages >= FewestTextPages(size))
            .ToList();

    // Below this even a German story has too few words to half fill the larger book.
    private static int FewestTextPages(int size) => size switch
    {
        16 => 1,
        32 => 9,
        _ => 18
    };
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

using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

public sealed record AgeBand(string Value, string Label);

public sealed record StoryLibraryViewModel(string? AgeGroup, IReadOnlyList<StoryInfo> Stories)
{
    // The age bands of the story library folders.
    public static IReadOnlyList<AgeBand> Bands { get; } =
    [
        new("preschool", "Preschool"),
        new("class1-4", "Class 1 to 4"),
        new("age11-14", "Age 11 to 14"),
        new("age15-18", "Age 15 to 18"),
    ];

    public static string LabelFor(string ageGroup) =>
        Bands.FirstOrDefault(b => b.Value == ageGroup)?.Label ?? ageGroup;
}

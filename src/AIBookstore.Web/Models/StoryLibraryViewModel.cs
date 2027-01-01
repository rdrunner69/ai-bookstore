using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

public sealed record StoryLibraryViewModel(string? AgeGroup, IReadOnlyList<StoryInfo> Stories)
{
    // The age bands of the story library folders. Labels are the Catalog resources "Age_<value>".
    public static IReadOnlyList<string> AgeGroups { get; } = ["preschool", "class1-4", "age11-14", "age15-18"];
}

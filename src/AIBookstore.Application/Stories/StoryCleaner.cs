namespace AIBookstore.Application.Stories;

public sealed record CleanedStory(IReadOnlyList<string> Paragraphs, IReadOnlyList<string> Warnings);

public static class StoryCleaner
{
    public static CleanedStory Clean(string body, string title)
    {
        return new CleanedStory([], []);
    }
}

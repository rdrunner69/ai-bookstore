namespace AIBookstore.Application.Stories;

public sealed record ParsedStory(string Title, IReadOnlyList<string> Tags, string AgeGroup, string Body);

public static class StoryParser
{
    public static ParsedStory Parse(string fileText)
    {
        return new ParsedStory(string.Empty, [], string.Empty, string.Empty);
    }
}

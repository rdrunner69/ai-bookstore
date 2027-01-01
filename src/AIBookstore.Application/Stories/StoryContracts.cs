namespace AIBookstore.Application.Stories;

public sealed record StoryInfo(string Id, string Title, string AgeGroup, bool IsTemplate)
{
    /// <summary>A template that nobody has approved yet.</summary>
    public bool IsDraft { get; init; }

    /// <summary>All tags of the story file, in file order.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The raw story text, for the search index.</summary>
    public string Body { get; init; } = string.Empty;
}

public sealed record StoryPage(int Number, string Text, string ArtNote);

public interface IStoryCatalog
{
    Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default);

    Task<string?> ReadAsync(string storyId, CancellationToken ct = default);
}

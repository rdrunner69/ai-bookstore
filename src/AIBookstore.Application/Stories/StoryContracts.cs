namespace AIBookstore.Application.Stories;

public sealed record StoryInfo(string Id, string Title, string AgeGroup, bool IsTemplate)
{
    /// <summary>A template that nobody has approved yet.</summary>
    public bool IsDraft { get; init; }

    /// <summary>A translation left the title as written.</summary>
    public bool IsTitleUntranslated { get; init; }

    /// <summary>All tags of the story file, in file order.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The raw story text, for the search index.</summary>
    public string Body { get; init; } = string.Empty;

    /// <summary>The language the story was written in.</summary>
    public string Language { get; init; } = "en";
}

public sealed record StoryPage(int Number, string Text, string ArtNote)
{
    /// <summary>The text blocks of this page (from 0) that are still in the original language.</summary>
    public IReadOnlyList<int> OriginalBlocks { get; init; } = [];

    /// <summary>The page follows a page break or holds a chapter heading.</summary>
    public bool StartsScene { get; init; }
}

public interface IStoryCatalog
{
    Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default);

    Task<string?> ReadAsync(string storyId, CancellationToken ct = default);

    /// <summary>The stored variant of a readable story, or null.</summary>
    Task<ParsedStory?> ReadVariantAsync(string storyId, string language, CancellationToken ct = default) =>
        Task.FromResult<ParsedStory?>(null);
}

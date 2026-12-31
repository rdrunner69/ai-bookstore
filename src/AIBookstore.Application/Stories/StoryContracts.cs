namespace AIBookstore.Application.Stories;

public sealed record StoryInfo(string Id, string Title, string AgeGroup, bool IsTemplate);

public sealed record StoryPage(int Number, string Text, string ArtNote);

public interface IStoryCatalog
{
    Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default);

    Task<string?> ReadAsync(string storyId, CancellationToken ct = default);
}

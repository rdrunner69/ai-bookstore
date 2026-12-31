using System.Collections.Concurrent;
using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Tests;

/// <summary>Filters by exact age group and records every filter it was asked for.</summary>
public sealed class FakeStoryCatalog : IStoryCatalog
{
    private readonly IReadOnlyList<StoryInfo> _stories;
    private readonly ConcurrentQueue<string?> _requested = new();

    public FakeStoryCatalog(params StoryInfo[] stories) => _stories = stories;

    /// <summary>Raw story files by id, returned by ReadAsync.</summary>
    public Dictionary<string, string> Texts { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<string?> RequestedAgeGroups => _requested.ToArray();

    public Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default)
    {
        _requested.Enqueue(ageGroup);
        IReadOnlyList<StoryInfo> result = _stories
            .Where(s => ageGroup is null || s.AgeGroup == ageGroup)
            .ToArray();
        return Task.FromResult(result);
    }

    public Task<string?> ReadAsync(string storyId, CancellationToken ct = default) =>
        Task.FromResult(Texts.GetValueOrDefault(storyId));
}

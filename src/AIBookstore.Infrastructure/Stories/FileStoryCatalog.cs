using AIBookstore.Application.Logging;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Stories;

public sealed class FileStoryCatalog : IStoryCatalog
{
    private readonly string _libraryPath;
    private readonly ILogService<FileStoryCatalog> _log;

    public FileStoryCatalog(string libraryPath, ILogService<FileStoryCatalog> log)
    {
        _libraryPath = libraryPath;
        _log = log;
    }

    public Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default)
    {
        return Task.FromResult<IReadOnlyList<StoryInfo>>([]);
    }

    public Task<string?> ReadAsync(string storyId, CancellationToken ct = default)
    {
        return Task.FromResult<string?>(null);
    }
}

using AIBookstore.Application.Logging;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Stories;

public sealed class FileStoryCatalog : IStoryCatalog
{
    private const string Extension = ".txt";
    private const int MaxLinks = 40;

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string _libraryPath;
    private readonly ILogService<FileStoryCatalog> _log;

    public FileStoryCatalog(string libraryPath, ILogService<FileStoryCatalog> log)
    {
        _libraryPath = libraryPath;
        _log = log;
    }

    public async Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default)
    {
        var stories = new List<StoryInfo>();
        var root = Resolve(Path.GetFullPath(_libraryPath));
        if (root is null || !Directory.Exists(root))
        {
            return stories;
        }

        var pending = new Stack<string>();
        pending.Push(string.Empty);
        var visited = new HashSet<string>(StringComparer.FromComparison(PathComparison));

        while (pending.TryPop(out var relative))
        {
            ct.ThrowIfCancellationRequested();
            var directory = ResolveInside(root, relative);
            if (directory is null || !visited.Add(directory))
            {
                continue;
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                pending.Push(Combine(relative, Path.GetFileName(child)));
            }

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(file);
                if (!name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var id = Combine(relative, name[..^Extension.Length]);
                var info = await LoadAsync(root, Combine(relative, name), id, ct);
                if (info is not null && (ageGroup is null || info.AgeGroup == ageGroup))
                {
                    stories.Add(info);
                }
            }
        }

        return stories.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
    }

    public async Task<string?> ReadAsync(string storyId, CancellationToken ct = default)
    {
        var root = Resolve(Path.GetFullPath(_libraryPath));
        if (root is null || !IsSafeId(storyId))
        {
            return null;
        }

        var path = ResolveInside(root, storyId + Extension);
        return path is not null && File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : null;
    }

    private async Task<StoryInfo?> LoadAsync(string root, string relative, string id, CancellationToken ct)
    {
        try
        {
            var path = ResolveInside(root, relative);
            if (path is null)
            {
                _log.Warning("Story {StoryId} skipped: {Reason}", id, "OutsideLibrary");
                return null;
            }

            var story = StoryParser.Parse(await File.ReadAllTextAsync(path, ct));
            return new StoryInfo(id, story.Title, story.AgeGroup, story.IsTemplate);
        }
        catch (StoryFormatException ex)
        {
            _log.Warning("Story {StoryId} skipped: {Reason}", id, ex.Reason);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warning("Story {StoryId} skipped: {Reason}", id, ex.GetType().Name);
        }

        return null;
    }

    // Ids are relative, '/'-separated names: no traversal, drive, stream or rooted forms.
    private static bool IsSafeId(string storyId) =>
        !string.IsNullOrWhiteSpace(storyId)
        && storyId.IndexOfAny(['\\', ':', '\0']) < 0
        && storyId.Split('/').All(part => part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' '));

    private static string Combine(string relative, string name) =>
        relative.Length == 0 ? name : relative + "/" + name;

    // The real location of a path below the root, or null if links take it outside.
    private static string? ResolveInside(string root, string relative)
    {
        var resolved = Resolve(Path.Combine(root, relative));
        if (resolved is null)
        {
            return null;
        }

        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return resolved.Equals(root, PathComparison) || resolved.StartsWith(prefix, PathComparison)
            ? resolved
            : null;
    }

    // Follows every link in every segment; ResolveLinkTarget alone ignores linked parents.
    private static string? Resolve(string fullPath)
    {
        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        var current = Path.GetPathRoot(fullPath)!;
        var parts = new LinkedList<string>(
            fullPath[current.Length..].Split(separators, StringSplitOptions.RemoveEmptyEntries));
        var links = 0;

        while (parts.First is { } first)
        {
            parts.RemoveFirst();
            if (first.Value == ".")
            {
                continue;
            }

            if (first.Value == "..")
            {
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }

            var next = Path.Combine(current, first.Value);
            var target = new FileInfo(next).LinkTarget;
            if (target is null)
            {
                current = next;
                continue;
            }

            if (++links > MaxLinks)
            {
                return null;
            }

            if (Path.IsPathRooted(target))
            {
                var absolute = Path.GetFullPath(target, current);
                current = Path.GetPathRoot(absolute)!;
                target = absolute[current.Length..];
            }

            foreach (var part in target.Split(separators, StringSplitOptions.RemoveEmptyEntries).Reverse())
            {
                parts.AddFirst(part);
            }
        }

        return current;
    }
}

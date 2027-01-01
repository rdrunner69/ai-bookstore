using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using AIBookstore.Application.Logging;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Stories;

public sealed class FileStoryCatalog : IStoryCatalog
{
    private const string Extension = ".txt";
    private const int MaxLinks = 40;
    private const string DraftFolder = "templates-draft";

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string _libraryPath;
    private readonly string _variantPath;
    private readonly ILogService<FileStoryCatalog> _log;

    private readonly bool _allowDrafts;

    // Parsed files by resolved path. An entry counts only while time and size are unchanged.
    // The draft and link checks are not cached: they run on every request.
    private readonly ConcurrentDictionary<string, Parsed> _cache = new(StringComparer.FromComparison(PathComparison));

    private sealed record Parsed(DateTime Written, long Length, ParsedStory? Story, StoryFormatReason? Reason);

    /// <param name="allowDrafts">
    /// Serve stories in or under a folder named templates-draft. Only for Development.
    /// </param>
    /// <param name="variantPath">
    /// Where translations are, as language/id.txt. By default the folder beside the library.
    /// </param>
    public FileStoryCatalog(
        string libraryPath, ILogService<FileStoryCatalog> log, bool allowDrafts = false, string? variantPath = null)
    {
        _libraryPath = libraryPath;
        _variantPath = variantPath ?? DefaultVariantPath(libraryPath);
        _log = log;
        _allowDrafts = allowDrafts;
    }

    public async Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default)
    {
        var stories = new List<StoryInfo>();
        var root = Resolve(Path.GetFullPath(_libraryPath), out var draftRoot);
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
            var directory = ResolveInside(root, relative, out _);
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
                var info = await LoadAsync(root, draftRoot, Combine(relative, name), id, ct);
                if (info is not null && (ageGroup is null || info.AgeGroup == ageGroup))
                {
                    stories.Add(info);
                }
            }
        }

        return stories.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
    }

    public async Task<string?> ReadAsync(string storyId, CancellationToken ct = default) =>
        FindFile(_libraryPath, storyId) is { } path ? await File.ReadAllTextAsync(path, ct) : null;

    public static string DefaultVariantPath(string libraryPath) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(libraryPath)) + "-variants";

    // A variant is served only for a story that is itself readable, and passes the same path checks.
    public async Task<ParsedStory?> ReadVariantAsync(string storyId, string language, CancellationToken ct = default)
    {
        // The existence test only spares the link checks for the many stories without a variant.
        if (!StoryVariants.Languages.Contains(language) || !IsSafeId(storyId)
            || !File.Exists(Path.Combine(_variantPath, language, storyId + Extension))
            || !IsReadable(_libraryPath, storyId))
        {
            return null;
        }

        var relative = language + "/" + storyId;
        if (!IsReadable(_variantPath, relative))
        {
            return null;
        }

        try
        {
            var root = Resolve(Path.GetFullPath(_variantPath), out _)!;
            var path = ResolveInside(root, relative + Extension, out _)!;
            return (await ParseAsync(path, ct)).Story;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warning("Story {StoryId} skipped: {Reason}", storyId, ex.GetType().Name);
            return null;
        }
    }

    private bool IsReadable(string folder, string id) => FindFile(folder, id) is not null;

    // The file behind an id, or null if it is unsafe, missing, outside the folder or a hidden draft.
    private string? FindFile(string folder, string id)
    {
        var root = Resolve(Path.GetFullPath(folder), out var draftRoot);
        if (root is null || !IsSafeId(id))
        {
            return null;
        }

        var path = ResolveInside(root, id + Extension, out var draft);
        return path is null || ((draftRoot || draft) && !_allowDrafts) || !File.Exists(path) ? null : path;
    }

    private async Task<StoryInfo?> LoadAsync(
        string root, bool draftRoot, string relative, string id, CancellationToken ct)
    {
        try
        {
            var path = ResolveInside(root, relative, out var draft);
            if (path is null)
            {
                _log.Warning("Story {StoryId} skipped: {Reason}", id, "OutsideLibrary");
                return null;
            }

            draft |= draftRoot;
            if (draft && !_allowDrafts)
            {
                _log.Debug("Story {StoryId} skipped: {Reason}", id, "Draft");
                return null;
            }

            var parsed = await ParseAsync(path, ct);
            if (parsed.Story is not { } story)
            {
                _log.Warning("Story {StoryId} skipped: {Reason}", id, parsed.Reason!.Value);
                return null;
            }

            return new StoryInfo(id, story.Title, story.AgeGroup, story.IsTemplate)
            {
                IsDraft = draft,
                Tags = story.Tags,
                Body = story.Body,
                Language = story.Language
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warning("Story {StoryId} skipped: {Reason}", id, ex.GetType().Name);
        }

        return null;
    }

    private async Task<Parsed> ParseAsync(string path, CancellationToken ct)
    {
        // Taken before reading, so a change during the read is picked up next time.
        var file = new FileInfo(path);
        var written = file.LastWriteTimeUtc;
        var length = file.Length;
        if (_cache.TryGetValue(path, out var known) && known.Written == written && known.Length == length)
        {
            return known;
        }

        var text = await File.ReadAllTextAsync(path, ct);
        Parsed parsed;
        try
        {
            parsed = new Parsed(written, length, StoryParser.Parse(text), null);
        }
        catch (StoryFormatException ex)
        {
            parsed = new Parsed(written, length, null, ex.Reason);
        }

        _cache[path] = parsed;
        return parsed;
    }

    // Ids are relative, '/'-separated names: no traversal, drive, stream or rooted forms.
    private static bool IsSafeId(string storyId) =>
        !string.IsNullOrWhiteSpace(storyId)
        && storyId.IndexOfAny(['\\', ':', '\0']) < 0
        && storyId.Split('/').All(part => part.Length > 0 && !part.EndsWith('.') && !part.EndsWith(' '));

    private static string Combine(string relative, string name) =>
        relative.Length == 0 ? name : relative + "/" + name;

    // The real location of a path below the root, or null if links take it outside.
    private static string? ResolveInside(string root, string relative, out bool draft)
    {
        var resolved = Resolve(Path.Combine(root, relative), out draft);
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
    // draft is set if any folder or link passed on the way is named templates-draft.
    private static string? Resolve(string fullPath, out bool draft)
    {
        draft = false;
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
            draft |= IsDraftFolder(next);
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

    private static bool IsDraftFolder(string path)
    {
        // A Windows short name (TEMPLA~1) must not hide the real one.
        if (OperatingSystem.IsWindows() && Path.GetFileName(path).Contains('~'))
        {
            var buffer = new char[short.MaxValue];
            var length = GetLongPathName(path, buffer, buffer.Length);
            if (length > 0 && length < buffer.Length)
            {
                path = new string(buffer, 0, length);
            }
        }

        return Path.GetFileName(path).Equals(DraftFolder, StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode)]
    private static extern int GetLongPathName(string shortPath, [Out] char[] longPath, int size);
}

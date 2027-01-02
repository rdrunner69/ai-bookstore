namespace StoryTool;

/// <summary>Where drafts may go. A folder is judged by where its links lead, not by its spelling.</summary>
internal static class OutputFolder
{
    // A link that leads to a link is followed again; more than this is a loop.
    private const int MaxLinks = 40;

    // \\?\ and \\.\ paths and network shares can name any folder without looking like it.
    public static bool IsDeviceOrNetwork(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal)
        || path.StartsWith("//", StringComparison.Ordinal)
        || path.StartsWith(@"\??\", StringComparison.Ordinal);

    // The full path with the link in every existing segment replaced by its target.
    public static string Resolve(string path) => Resolve(path, MaxLinks);

    private static string Resolve(string path, int linksLeft)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetDirectoryName(full) is not { } parent)
        {
            return full;
        }

        var here = Path.Combine(Resolve(parent, linksLeft), Path.GetFileName(full));
        if (new DirectoryInfo(here).LinkTarget is not { } target)
        {
            return here;
        }

        return linksLeft > 0
            ? Resolve(Path.GetFullPath(target, Path.GetDirectoryName(here)!), linksLeft - 1)
            : throw new IOException($"Too many links: {path}");
    }
}

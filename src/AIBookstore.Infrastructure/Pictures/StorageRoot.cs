namespace AIBookstore.Infrastructure.Pictures;

/// <summary>Where the local file store may live: never where the site or the repository could serve or commit it.</summary>
public static class StorageRoot
{
    public static string Resolve(string? configured, string contentRoot, string? webRoot)
    {
        var root = configured;
        if (string.IsNullOrWhiteSpace(root))
        {
            var local = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            if (local.Length == 0) throw new InvalidOperationException("Set Storage:LocalRoot: there is no local application data folder.");
            root = Path.Combine(local, "AIBookstore", "files");
        }

        // Checked first: a network or device spelling of a local folder would slip past the comparisons below.
        RefuseNetworkOrDevice(root);

        // A relative path would depend on the folder the process was started from.
        if (!Path.IsPathFullyQualified(root)) throw new InvalidOperationException("Storage:LocalRoot must be an absolute path.");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

        var real = FollowLinks(root);
        RefuseNetworkOrDevice(real); // a link may point at such a spelling
        foreach (var forbidden in new[] { contentRoot, webRoot, RepositoryOf(contentRoot) })
        {
            if (!string.IsNullOrEmpty(forbidden) && IsWithin(real, FollowLinks(Path.GetFullPath(forbidden))))
                throw new InvalidOperationException("Storage:LocalRoot must be outside the web root, the content root and the repository.");
        }

        return root;
    }

    /// <summary>UNC (<c>\\server\share</c>) and device paths (<c>\\?\</c>, <c>\\.\</c>, <c>\??\</c>).</summary>
    private static void RefuseNetworkOrDevice(string path)
    {
        var slashed = path.Replace('\\', '/');
        if (slashed.StartsWith("//", StringComparison.Ordinal) || slashed.StartsWith("/??/", StringComparison.Ordinal))
            throw new InvalidOperationException("Storage:LocalRoot must be a local folder, not a network or device path.");
    }

    private static string? RepositoryOf(string contentRoot)
    {
        for (var folder = new DirectoryInfo(Path.GetFullPath(contentRoot)); folder is not null; folder = folder.Parent)
        {
            var git = Path.Combine(folder.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git) || File.Exists(Path.Combine(folder.FullName, "AIBookstore.sln")))
                return folder.FullName;
        }

        return null;
    }

    /// <summary>The path with every existing link or junction replaced by its target.</summary>
    private static string FollowLinks(string path)
    {
        var current = Path.GetPathRoot(path)!;
        foreach (var part in path[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            var folder = new DirectoryInfo(current);
            if (folder.Exists && folder.ResolveLinkTarget(returnFinalTarget: true) is { } target) current = target.FullName;
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    // Ignoring case everywhere refuses more, never less.
    private static bool IsWithin(string path, string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        return path.Equals(folder, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }
}

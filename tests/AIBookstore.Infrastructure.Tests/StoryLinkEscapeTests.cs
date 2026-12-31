using System.Diagnostics;
using AIBookstore.Application.Logging;
using AIBookstore.Infrastructure.Stories;

namespace AIBookstore.Infrastructure.Tests;

public enum LinkKind { DirectorySymlink, FileSymlink, Junction }

/// <summary>Creates links, and reports whether this OS and account allow it.</summary>
internal static class Links
{
    public static bool TryCreate(LinkKind kind, string link, string target)
    {
        try
        {
            switch (kind)
            {
                case LinkKind.DirectorySymlink:
                    Directory.CreateSymbolicLink(link, target);
                    break;
                case LinkKind.FileSymlink:
                    File.CreateSymbolicLink(link, target);
                    break;
                default:
                    if (!OperatingSystem.IsWindows())
                    {
                        return false;
                    }

                    // .NET has no junction API; mklink /J needs no special privilege.
                    using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
                    {
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    })!)
                    {
                        process.WaitForExit();
                        return process.ExitCode == 0;
                    }
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    // Removes links first, so a recursive delete never follows one.
    public static void DeleteTree(string path)
    {
        foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null)
            {
                entry.Delete();
            }
            else if (entry is DirectoryInfo directory)
            {
                DeleteTree(directory.FullName);
            }
        }

        Directory.Delete(path, recursive: true);
    }
}

/// <summary>A Theory row that is reported as skipped when the OS refuses to create the link.</summary>
internal sealed class LinkFactAttribute : FactAttribute
{
    public LinkFactAttribute(LinkKind kind)
    {
        var probe = Directory.CreateTempSubdirectory("link-probe-").FullName;
        try
        {
            var target = Path.Combine(probe, "target");
            if (kind == LinkKind.FileSymlink)
            {
                File.WriteAllText(target, "x");
            }
            else
            {
                Directory.CreateDirectory(target);
            }

            if (!Links.TryCreate(kind, Path.Combine(probe, "link"), target))
            {
                Skip = $"The OS refused to create a {kind}.";
            }
        }
        finally
        {
            Links.DeleteTree(probe);
        }
    }
}

/// <summary>Review finding #30 (3): links inside the story folder must not lead out of it.</summary>
public sealed class StoryLinkEscapeTests : IDisposable
{
    private const string Inside = "TITLE: The Fox\nAGE: preschool\n---\nA fox ran.\n";
    private const string Outside = "TITLE: Secret\nAGE: preschool\n---\nA secret.\n";

    private readonly string _temp = Directory.CreateTempSubdirectory("catalog-links-").FullName;
    private readonly string _root;
    private readonly string _outside;

    public StoryLinkEscapeTests()
    {
        _root = Path.Combine(_temp, "library");
        _outside = Path.Combine(_temp, "outside");
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_root, "fox.txt"), Inside);
        File.WriteAllText(Path.Combine(_outside, "secret.txt"), Outside);
    }

    public void Dispose() => Links.DeleteTree(_temp);

    // #30 T3
    [LinkFact(LinkKind.DirectorySymlink)]
    public Task DirectorySymlinkToOutside_IsNotListedOrReadable() =>
        AssertNotServed(LinkKind.DirectorySymlink, "escape", _outside, "escape/secret");

    // #30 T3
    [LinkFact(LinkKind.FileSymlink)]
    public Task FileSymlinkToOutside_IsNotListedOrReadable() =>
        AssertNotServed(LinkKind.FileSymlink, "escape.txt", Path.Combine(_outside, "secret.txt"), "escape");

    // #30 T3
    [LinkFact(LinkKind.Junction)]
    public Task JunctionToOutside_IsNotListedOrReadable() =>
        AssertNotServed(LinkKind.Junction, "escape", _outside, "escape/secret");

    private async Task AssertNotServed(LinkKind kind, string linkName, string target, string id)
    {
        var link = Path.Combine(_root, linkName);
        Assert.True(Links.TryCreate(kind, link, target), "The link could not be created.");
        // The link really works, so only the catalog can be what hides the story.
        var through = kind == LinkKind.FileSymlink ? link : Path.Combine(link, "secret.txt");
        Assert.Equal(Outside, File.ReadAllText(through));
        var catalog = new FileStoryCatalog(_root, new SilentLog());

        var listed = await catalog.ListAsync(null);
        var text = await catalog.ReadAsync(id);

        Assert.Equal("fox", Assert.Single(listed).Id);
        Assert.Null(text);
        Assert.Equal(Inside, await catalog.ReadAsync("fox"));
    }

    private sealed class SilentLog : ILogService<FileStoryCatalog>
    {
        public void Trace(string messageTemplate, params object?[] args) { }
        public void Debug(string messageTemplate, params object?[] args) { }
        public void Info(string messageTemplate, params object?[] args) { }
        public void Warning(string messageTemplate, params object?[] args) { }
        public void Error(Exception? exception, string messageTemplate, params object?[] args) { }
    }
}

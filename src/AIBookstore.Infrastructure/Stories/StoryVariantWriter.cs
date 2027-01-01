using System.Text;
using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Stories;

/// <summary>Writes story variants beside the library; the library itself is never written to.</summary>
public sealed class StoryVariantWriter
{
    private readonly string _variants;

    public StoryVariantWriter(string libraryPath, string variantPath)
    {
        var library = Path.TrimEndingDirectorySeparator(Path.GetFullPath(libraryPath));
        _variants = Path.TrimEndingDirectorySeparator(Path.GetFullPath(variantPath));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if ((_variants + Path.DirectorySeparatorChar).StartsWith(library + Path.DirectorySeparatorChar, comparison))
        {
            throw new ArgumentException("Variants must be stored outside the story library.", nameof(variantPath));
        }
    }

    /// <summary>A person approved this file, even if it can no longer be read as a story.</summary>
    public bool IsReviewed(string storyId, string language)
    {
        var path = PathOf(storyId, language);
        return File.Exists(path)
            && File.ReadLines(path).TakeWhile(l => l.Trim() != "---").Any(l => l.Trim() == "TRANSLATION: reviewed");
    }

    /// <summary>The file appears complete or not at all.</summary>
    public async Task WriteAsync(string storyId, string language, string text, CancellationToken ct = default)
    {
        var path = PathOf(storyId, language);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, text, new UTF8Encoding(false), ct);
        File.Move(temporary, path, overwrite: true);
    }

    private string PathOf(string storyId, string language)
    {
        if (!StoryVariants.Languages.Contains(language))
        {
            throw new ArgumentException("Unknown language.", nameof(language));
        }

        var folder = Path.Combine(_variants, language);
        var path = Path.GetFullPath(Path.Combine(folder, storyId + ".txt"));
        if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Not a story id.", nameof(storyId));
        }

        // A link in the variant folder could lead back into the library.
        for (var part = path; part is not null && part.Length >= _variants.Length; part = Path.GetDirectoryName(part))
        {
            if (new FileInfo(part).LinkTarget is not null)
            {
                throw new IOException("The variant folder contains a link.");
            }
        }

        return path;
    }
}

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
        if (!File.Exists(path))
        {
            return false;
        }

        // What the shop calls reviewed, and also an indented or repeated line a person wrote.
        var text = File.ReadAllText(path);
        return StoryParser.IsReviewed(text)
            || text.ReplaceLineEndings("\n").Split('\n')
                .TakeWhile(l => l.Trim() != "---").Any(l => l.Trim() == "TRANSLATION: reviewed");
    }

    /// <summary>The stored file as written, or null if there is none.</summary>
    public async Task<string?> ReadAsync(string storyId, string language, CancellationToken ct = default)
    {
        var path = PathOf(storyId, language);
        return File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : null;
    }

    /// <summary>
    /// The file appears complete or not at all. False, and nothing changed, if a person has
    /// approved the file in the meantime.
    /// </summary>
    public async Task<bool> WriteAsync(string storyId, string language, string text, CancellationToken ct = default)
    {
        var path = PathOf(storyId, language);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, new UTF8Encoding(false), ct);
            if (IsReviewed(storyId, language))
            {
                return false;
            }

            File.Move(temporary, path, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Removes a variant. False, and nothing changed, if a person has approved it.</summary>
    public bool Delete(string storyId, string language)
    {
        if (IsReviewed(storyId, language))
        {
            return false;
        }

        File.Delete(PathOf(storyId, language));
        return true;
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

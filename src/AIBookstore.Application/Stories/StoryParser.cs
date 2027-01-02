using System.Globalization;

namespace AIBookstore.Application.Stories;

public sealed record ParsedStory(string Title, IReadOnlyList<string> Tags, string AgeGroup, string Body)
{
    public bool IsTemplate { get; init; }

    /// <summary>Two-letter language of the text. Files that name none are English.</summary>
    public string Language { get; init; } = "en";

    /// <summary>A variant a person has approved. Anything else is an unreviewed translation.</summary>
    public bool IsReviewed { get; init; }

    /// <summary>The hash of the text a variant was translated from, empty if the file names none.</summary>
    public string SourceHash { get; init; } = string.Empty;

    /// <summary>Where the story came from, empty if the file names nobody. A variant takes its original's.</summary>
    public string Source { get; init; } = string.Empty;

    public bool IsPublicDomain => Tags.Contains("public-domain", StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What a variant leaves in the original language: paragraph numbers from 1, and 0 for the title.
    /// </summary>
    public IReadOnlyList<int> Untranslated { get; init; } = [];
}

public static class StoryParser
{
    private const int MaxSourceLength = 120;
    private static readonly string[] AgeGroups = ["preschool", "class1-4", "age11-14", "age15-18"];
    private static readonly string[] HeaderKeys =
        ["TITLE:", "TAGS:", "AGE:", "KIND:", "LANGUAGE:", "LANG:", "TRANSLATION:", "SOURCE:", "PARTIAL:"];

    public static ParsedStory Parse(string fileText)
    {
        var lines = fileText.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        var separator = Array.FindIndex(lines, line => line.Trim() == "---");
        if (separator < 0)
        {
            throw new StoryFormatException(StoryFormatReason.MissingSeparator);
        }

        var header = lines[..separator];

        var title = ReadTitle(header);
        if (title.Length == 0)
        {
            throw new StoryFormatException(StoryFormatReason.MissingTitle);
        }

        var age = ReadValue(header, "AGE:");
        if (!AgeGroups.Contains(age))
        {
            throw new StoryFormatException(StoryFormatReason.MissingAge);
        }

        var body = string.Join('\n', lines[(separator + 1)..]);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new StoryFormatException(StoryFormatReason.EmptyBody);
        }

        var tags = ReadValue(header, "TAGS:")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Story sources say "LANG:" (store design), translated variants "LANGUAGE:".
        var language = ReadValue(header, "LANGUAGE:");
        if (language.Length == 0)
        {
            language = ReadValue(header, "LANG:");
        }

        if (language.Length == 0)
        {
            language = "en";
        }

        var isTemplate = ReadValue(header, "KIND:") == "template";
        if (isTemplate)
        {
            // Art notes are never personalised, so a token there is an authoring error.
            if (body.Split('\n').Any(line => StoryMarkers.IsArtLine(line) && line.AsSpan().IndexOfAny('{', '}') >= 0))
            {
                throw new StoryFormatException(StoryFormatReason.BraceInArtNote);
            }

            ValidateTemplate(title, body, language, ReadNumbers(header, "PARTIAL:"));
        }

        // "SOURCE:" credits a story; in a file with a "TRANSLATION:" line it is the hash of the original text.
        var source = ReadValue(header, "SOURCE:");
        var isVariant = header.Any(line => line.StartsWith("TRANSLATION:", StringComparison.Ordinal));

        return new ParsedStory(title, tags, age, body)
        {
            IsTemplate = isTemplate,
            Language = language,
            IsReviewed = SaysReviewed(header),
            SourceHash = isVariant ? source : string.Empty,
            Source = isVariant ? string.Empty : Credit(source),
            Untranslated = ReadNumbers(header, "PARTIAL:")
        };
    }

    // The credit is printed as written, never personalised: one with a token is dropped.
    private static string Credit(string source)
    {
        if (source.AsSpan().IndexOfAny('{', '}') >= 0)
        {
            return string.Empty;
        }

        if (source.Length <= MaxSourceLength)
        {
            return source;
        }

        // Room for the ellipsis, and never half of a surrogate pair.
        var end = MaxSourceLength - 1;
        if (char.IsHighSurrogate(source[end - 1]))
        {
            end--;
        }

        return source[..end].TrimEnd() + "\u2026";
    }

    // What a variant names as left in English follows the English rules, such as "{name}'s".
    private static void ValidateTemplate(string title, string body, string language, IReadOnlyList<int> original)
    {
        if (original.Count == 0)
        {
            Personaliser.Validate(title, language);
            Personaliser.Validate(body, language);
            return;
        }

        Personaliser.Validate(title, original.Contains(0) ? "en" : language);
        Personaliser.Validate(body, "en");
        var paragraphs = StoryCleaner.Clean(body, title).Paragraphs;
        for (var i = 0; i < paragraphs.Count; i++)
        {
            if (!original.Contains(i + 1))
            {
                Personaliser.Validate(paragraphs[i], language);
            }
        }
    }

    /// <summary>
    /// Whether the header says a person approved the file, read as <see cref="Parse"/> reads it,
    /// also for a file that is otherwise no story.
    /// </summary>
    public static bool IsReviewed(string fileText) =>
        SaysReviewed(fileText.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n')
            .TakeWhile(line => line.Trim() != "---").ToArray());

    private static bool SaysReviewed(string[] header) => ReadValue(header, "TRANSLATION:") == "reviewed";

    // Anything that is not a number becomes -1, which no story has: the variant then fails validation.
    private static IReadOnlyList<int> ReadNumbers(string[] header, string key) =>
        ReadValue(header, key)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1)
            .ToArray();

    private static string ReadValue(string[] header, string key)
    {
        var line = Array.Find(header, l => l.StartsWith(key, StringComparison.Ordinal));
        return line is null ? string.Empty : line[key.Length..].Trim();
    }

    // Some titles run over several lines: the first non-empty one counts.
    private static string ReadTitle(string[] header)
    {
        var start = Array.FindIndex(header, l => l.StartsWith("TITLE:", StringComparison.Ordinal));
        if (start < 0)
        {
            return string.Empty;
        }

        var first = header[start]["TITLE:".Length..].Trim();
        if (first.Length > 0)
        {
            return first;
        }

        return header
            .Skip(start + 1)
            .TakeWhile(l => !HeaderKeys.Any(key => l.StartsWith(key, StringComparison.Ordinal)))
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.Length > 0) ?? string.Empty;
    }
}

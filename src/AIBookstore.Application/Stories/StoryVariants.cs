using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

/// <summary>How the shown text of a story relates to the language that was asked for.</summary>
public enum StoryTranslation
{
    /// <summary>The story was written in that language.</summary>
    Original,

    /// <summary>There is no usable variant: the original is shown instead.</summary>
    Fallback,

    /// <summary>A machine translation nobody has reviewed.</summary>
    Machine,

    /// <summary>A translation a person has approved.</summary>
    Reviewed
}

public sealed record LocalisedStory(ParsedStory Story, StoryTranslation Translation);

/// <summary>Chooses between a story and its variant in another language.</summary>
public static class StoryVariants
{
    /// <summary>The languages a variant can be stored in.</summary>
    public static IReadOnlyList<string> Languages { get; } = ["de", "en"];

    /// <summary>Identifies the text a variant was made from: the title and the paragraphs.</summary>
    public static string SourceHash(ParsedStory original)
    {
        var paragraphs = StoryCleaner.Clean(original.Body, original.Title).Paragraphs;
        var text = original.Title + "\n" + string.Join("\n\n", paragraphs);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    public static LocalisedStory Pick(ParsedStory original, ParsedStory? variant, string language)
    {
        if (original.Language == language)
        {
            return new(original, StoryTranslation.Original);
        }

        // A variant that no longer fits its story is not shown: age, kind and name slots must match.
        if (variant is null
            || variant.Language != language
            || variant.AgeGroup != original.AgeGroup
            || variant.IsTemplate != original.IsTemplate
            // Made from an earlier text. Variants from before the hash existed name none and stay usable.
            || (variant.SourceHash.Length > 0 && variant.SourceHash != SourceHash(original))
            || (original.IsTemplate && TemplateTokens.Count(variant.Body) is var (names, wordings)
                && (names > 0, wordings > 0) != HasTokens(original.Body)))
        {
            return new(original, StoryTranslation.Fallback);
        }

        return new(
            variant with
            {
                Tags = original.Tags,
                Source = original.Source,
                Untranslated = StillOriginal(original, variant)
            },
            variant.IsReviewed ? StoryTranslation.Reviewed : StoryTranslation.Machine);
    }

    // What the header names and the text still shows as written: a reviewer may have translated it since.
    private static IReadOnlyList<int> StillOriginal(ParsedStory original, ParsedStory variant)
    {
        if (variant.Untranslated.Count == 0)
        {
            return [];
        }

        var source = StoryCleaner.Clean(original.Body, original.Title).Paragraphs;
        var shown = StoryCleaner.Clean(variant.Body, variant.Title).Paragraphs;
        return variant.Untranslated
            .Where(n => n == 0
                ? variant.Title == original.Title
                : n > 0 && n <= source.Count && n <= shown.Count && shown[n - 1] == source[n - 1])
            .ToArray();
    }

    /// <summary>The story as a reader of the language gets it, with the stored variant if there is one.</summary>
    public static async Task<LocalisedStory> LocaliseAsync(
        this IStoryCatalog catalog, string storyId, ParsedStory original, string language, CancellationToken ct = default) =>
        Pick(
            original,
            original.Language == language ? null : await catalog.ReadVariantAsync(storyId, language, ct),
            language);

    /// <summary>The same for a listed story: title and text are those of the variant.</summary>
    public static async Task<(StoryInfo Info, StoryTranslation Translation)> LocaliseAsync(
        this IStoryCatalog catalog, StoryInfo info, string language, CancellationToken ct = default)
    {
        var original = new ParsedStory(info.Title, info.Tags, info.AgeGroup, info.Body)
        {
            IsTemplate = info.IsTemplate,
            Language = info.Language
        };
        var (story, translation) = await catalog.LocaliseAsync(info.Id, original, language, ct);
        return (
            info with { Title = story.Title, Body = story.Body, IsTitleUntranslated = story.Untranslated.Contains(0) },
            translation);
    }

    // A reviewer may reword, so only the presence of each kind of token is required here.
    private static (bool, bool) HasTokens(string body)
    {
        var (names, wordings) = TemplateTokens.Count(body);
        return (names > 0, wordings > 0);
    }
}

internal static class TemplateTokens
{
    /// <summary>How many name tokens and three-way wording tokens a text holds.</summary>
    public static (int Names, int Wordings) Count(string text) =>
        (Regex.Matches(text, @"\{name\}").Count, Regex.Matches(text, @"\{[^{}|]*\|[^{}|]*\|[^{}|]*\}").Count);
}

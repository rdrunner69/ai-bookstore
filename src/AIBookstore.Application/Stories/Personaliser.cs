using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

public static class Personaliser
{
    private const string NameToken = "{name}";

    // A name token, a three-way wording token, or a brace that belongs to neither.
    private static readonly Regex Token = new(
        @"\{name\}|\{([^{}|]*)\|([^{}|]*)\|([^{}|]*)\}|[{}]",
        RegexOptions.Compiled);

    private static readonly Regex BlankLine = new(@"\n\s*\n", RegexOptions.Compiled);

    // The name is exchanged by plain replacement, so nothing may be glued to it ("{name}s"),
    // not even a wording token, which turns into letters.
    private static readonly Regex GluedToName = new(
        @"[\p{L}\p{M}\p{Nd}]\{name\}|\{name\}[\p{L}\p{M}\p{Nd}]|\{name\}\{[^{}]*\|[^{}]*\}|\{[^{}]*\|[^{}]*\}\{name\}",
        RegexOptions.Compiled);

    // Apostrophes and what is typed instead of one. U+2018 is one too, unless it closes a
    // German quote opened by U+201A in the same paragraph: a blank line ends the search.
    // The look-behind follows the literal, so it only runs where {name} meets U+2018.
    private static readonly Regex ApostropheAfterName = new(
        @"\{name\}['\u2019\u00B4`]|\{name\}\u2018(?<!\u201A(?:[^\u2018\n]|\n(?![^\S\n]*\n))*\{name\}\u2018)",
        RegexOptions.Compiled);

    /// <summary>
    /// True if the name token is used in a way plain replacement gets wrong in the language.
    /// Only English has an apostrophe genitive ("{name}'s").
    /// </summary>
    internal static bool IsNameMisused(string text, string language) =>
        GluedToName.IsMatch(text) || (language != "en" && ApostropheAfterName.IsMatch(text));

    // Throws if a brace is used for anything but a valid token, or the name token is misused.
    // A caller that names no language gets the stricter German rule.
    public static void Validate(string body, string language = "de")
    {
        if (IsNameMisused(body, language))
        {
            throw new StoryFormatException(StoryFormatReason.BadTemplateToken);
        }

        foreach (Match match in Token.Matches(body))
        {
            if (match.Value != NameToken && !IsWordingToken(match))
            {
                throw new StoryFormatException(StoryFormatReason.BadTemplateToken);
            }
        }
    }

    // Replaces the tokens in one piece of text, in a single pass.
    public static string Personalise(string text, ChildName name, ChildWording wording)
    {
        // The language rules were applied when the story was loaded.
        Validate(text, "en");
        return Replace(text, name.Reveal(), wording);
    }

    // Personalises page text. Art notes stay as they are.
    public static IReadOnlyList<StoryPage> Personalise(
        ParsedStory story,
        IReadOnlyList<StoryPage> pages,
        ChildName name,
        ChildWording wording)
    {
        if (!story.IsTemplate)
        {
            throw new NotPersonalisableException();
        }

        return pages
            .Select(page => page with { Text = Personalise(page.Text, name, wording) })
            .ToList();
    }

    // For art notes: tokens become words that say nothing about the child.
    internal static string Anonymise(string text) => Replace(text, "the child", ChildWording.Neutral);

    private static string Replace(string text, string name, ChildWording wording) =>
        Token.Replace(text, match =>
        {
            if (match.Value == NameToken)
            {
                return name;
            }

            // A stray brace is kept: only classics can still hold one here.
            if (!match.Groups[1].Success)
            {
                return match.Value;
            }

            var option = wording switch
            {
                ChildWording.Boy => 1,
                ChildWording.Girl => 2,
                _ => 3
            };

            return match.Groups[option].Value;
        });

    // Three options, none blank, none running into another paragraph.
    private static bool IsWordingToken(Match match) =>
        match.Groups[1].Success &&
        match.Groups.Values.Skip(1).All(option =>
            !string.IsNullOrWhiteSpace(option.Value) &&
            !BlankLine.IsMatch(option.Value.ReplaceLineEndings("\n")));
}

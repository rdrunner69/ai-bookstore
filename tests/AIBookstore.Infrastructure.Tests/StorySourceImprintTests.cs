using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Books;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>
/// #80: the end sheet names where the story came from, or AI Bookstore.
/// "SOURCE:" is the credit in a story file; in a translated variant it stays the text hash.
/// </summary>
public class StorySourceImprintTests
{
    private static readonly string Text =
        "The fox ran home.\n\n" + string.Join("\n\n", Enumerable.Repeat(
            string.Join(' ', Enumerable.Repeat("word", 19)) + " end.", 2)) + "\n";

    private static ParsedStory Story(string extraHeader, string language = "en", string? body = null) => StoryParser.Parse(
        $"TITLE: The Fox\nTAGS: preschool\nAGE: preschool\nLANGUAGE: {language}\n{extraHeader}---\n{body ?? Text}");

    private static IReadOnlyList<string> EndSheet(
        ParsedStory story, StoryTranslation translation = StoryTranslation.Original)
    {
        var result = new BookDocumentBuilder(new ResxBookTextSource()).Build(new BookSource(
            story, "preschool/fox", IsDraft: false, Child: null, string.Empty, translation));
        Assert.Null(result.Failure);
        var end = result.Document!.Pages[^1];
        Assert.Equal(BookPageKind.End, end.Kind);
        return end.Paragraphs;
    }

    private static string Rights(string language) =>
        new ResxBookTextSource().For(language, string.Empty, StoryTranslation.Original).Imprint[0];

    // T1
    [Theory]
    [InlineData("en", "Source: Brothers Grimm")]
    [InlineData("de", "Quelle: Brothers Grimm")]
    public void Build_StoryWithSource_ImprintNamesIt(string language, string expected)
    {
        var end = EndSheet(Story("SOURCE: Brothers Grimm\n", language));

        Assert.Equal([Rights(language), expected], end);
    }

    // T2
    [Theory]
    [InlineData("en", "", "Source: AI Bookstore")]
    [InlineData("de", "", "Quelle: AI Bookstore")]
    [InlineData("en", "SOURCE:\n", "Source: AI Bookstore")]
    [InlineData("de", "SOURCE:   \n", "Quelle: AI Bookstore")]
    public void Build_NoSource_ImprintNamesAiBookstore(string language, string header, string expected)
    {
        var end = EndSheet(Story(header, language));

        Assert.Equal([Rights(language), expected], end);
    }

    // T3
    [Theory]
    [InlineData("en", "Source: AI Bookstore")]
    [InlineData("de", "Quelle: AI Bookstore")]
    public void Build_ShopsOwnStory_ImprintNamesAiBookstoreOnce(string language, string expected)
    {
        var end = EndSheet(Story("SOURCE: AI Bookstore\n", language));

        Assert.Equal([Rights(language), expected], end);
    }

    // A variant as StoryTranslator writes it: SOURCE: is the hash of the original text.
    private static ParsedStory Variant(ParsedStory original, string review) => StoryParser.Parse(
        "TITLE: Der Fuchs\nTAGS: preschool\nAGE: preschool\nLANGUAGE: de\n" +
        $"TRANSLATION: {review}\nSOURCE: {StoryVariants.SourceHash(original)}\n---\n" +
        "Der Fuchs lief heim.\n\n" + Text);

    // T4
    [Theory]
    [InlineData("machine", StoryTranslation.Machine)]
    [InlineData("reviewed", StoryTranslation.Reviewed)]
    public void Build_TranslatedStory_ImprintKeepsTheOriginalsSource(string review, StoryTranslation expected)
    {
        var original = Story("SOURCE: Brothers Grimm\n");
        var shown = StoryVariants.Pick(original, Variant(original, review), "de");
        Assert.Equal(expected, shown.Translation);

        var end = EndSheet(shown.Story, shown.Translation);

        Assert.Contains("Quelle: Brothers Grimm", end);
    }

    // T5
    [Fact]
    public void Build_TranslationOfStoryWithoutSource_NamesAiBookstoreAndNeverTheHash()
    {
        var original = Story(string.Empty);
        var shown = StoryVariants.Pick(original, Variant(original, "machine"), "de");
        Assert.Equal(StoryTranslation.Machine, shown.Translation);

        var end = EndSheet(shown.Story, shown.Translation);

        Assert.Contains("Quelle: AI Bookstore", end);
        Assert.DoesNotContain(end, line => line.Contains(StoryVariants.SourceHash(original), StringComparison.Ordinal));
    }

    // T6
    [Fact]
    public void Build_PersonalisedTemplate_ImprintKeepsTheSource()
    {
        var story = Story("KIND: template\nSOURCE: Brothers Grimm\n", body: "{name} ran home.\n\n" + Text);
        Assert.True(ChildName.TryCreate("Mira", out var name));

        var result = new BookDocumentBuilder(new ResxBookTextSource()).Build(new BookSource(
            story, "preschool/fox", IsDraft: false, (name!, ChildWording.Girl), string.Empty, StoryTranslation.Original));

        Assert.Null(result.Failure);
        Assert.Contains("Source: Brothers Grimm", result.Document!.Pages[^1].Paragraphs);
    }
}

using System.Text.Json;
using AIBookstore.Application.Stories;
using Xunit;

namespace AIBookstore.Application.Tests;

/// <summary>#61: a refused paragraph stays in English when partial translations are allowed.</summary>
public class PartialTranslationTests
{
    private const string Good = "The fox was in the wood and he was looking for the hen with her chicks.";
    private const string Bad = "The owl was in the tree and she was waiting for the night with her eggs.";
    private const string German = "Und die Der fox war in der wood und er war looking for der hen mit ihren chicks.";

    // Answers every text in German, except those about the owl, which come back empty.
    private sealed class FakeAi : IAiClient
    {
        public Func<string, string> Answer { get; set; } = text => text.Contains("owl", StringComparison.OrdinalIgnoreCase) ? "" : Translate(text);

        public Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default)
        {
            using var json = JsonDocument.Parse(data);
            var paragraphs = json.RootElement.GetProperty("paragraphs").EnumerateArray().Select(e => Answer(e.GetString()!));
            return Task.FromResult(JsonSerializer.Serialize(new { translations = paragraphs.ToArray() }));
        }
    }

    private static string Translate(string text) =>
        "Und die " + text.Replace("The ", "Der ").Replace("the ", "der ").Replace("and ", "und ")
            .Replace("was ", "war ").Replace("he ", "er ").Replace("with ", "mit ").Replace("her ", "ihren ");

    private static string Story(string body) => "TITLE: The Fox\nAGE: preschool\n---\n" + body;

    private static Task<string> Partial(string file, FakeAi? ai = null) =>
        new StoryTranslator(ai ?? new FakeAi()).TranslateAsync(file, "de", allowPartial: true);

    private static string[] Paragraphs(ParsedStory story) =>
        story.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task TranslateAsync_ParagraphRefused_KeepsTheOriginalAndRecordsItsNumber()
    {
        var variant = StoryParser.Parse(await Partial(Story($"{Good}\n\n[page]\n\n{Bad}\n\n{Good}\n")));

        Assert.Equal([German, "[page]", Bad, German], Paragraphs(variant));
        Assert.Equal([3], variant.Untranslated);
    }

    [Fact]
    public async Task TranslateAsync_NothingRefused_IsNotMarkedPartial()
    {
        var variant = await Partial(Story($"{Good}\n"));

        Assert.DoesNotContain("PARTIAL:", variant);
    }

    [Fact]
    public async Task TranslateAsync_PartialNotAllowed_RefusesTheStory()
    {
        var refused = await Assert.ThrowsAsync<StoryTranslationException>(
            () => new StoryTranslator(new FakeAi()).TranslateAsync(Story($"{Good}\n\n{Bad}\n"), "de"));

        Assert.Equal(TranslationFailure.Empty, refused.Reason);
    }

    [Fact]
    public async Task TranslateAsync_OneSentenceRefused_KeepsTheWholeParagraph()
    {
        var mixed = $"{Good} {Bad}";

        var variant = StoryParser.Parse(await Partial(Story($"{mixed}\n\n{Good}\n")));

        Assert.Equal([mixed, German], Paragraphs(variant));
        Assert.Equal([1], variant.Untranslated);
    }

    [Fact]
    public async Task TranslateAsync_EveryParagraphRefused_RefusesTheStory()
    {
        var refused = await Assert.ThrowsAsync<StoryTranslationException>(
            () => Partial(Story($"[art: an owl]\n\n{Bad}\n\n{Bad}\n")));

        Assert.Equal(TranslationFailure.Empty, refused.Reason);
    }

    [Fact]
    public async Task TranslateAsync_TitleRefused_KeepsTheTitleAndRecordsZero()
    {
        var variant = StoryParser.Parse(await Partial($"TITLE: The Owl\nAGE: preschool\n---\n{Good}\n"));

        Assert.Equal("The Owl", variant.Title);
        Assert.Equal([0], variant.Untranslated);
    }

    [Fact]
    public async Task Validate_PartialVariant_Passes()
    {
        var file = Story($"{Good}\n\n{Bad}\n");
        var variant = StoryParser.Parse(await Partial(file));

        Assert.Null(StoryTranslator.Validate(StoryParser.Parse(file), variant, "de"));
    }

    [Fact]
    public async Task Validate_ParagraphRecordedAsOriginalButChanged_Fails()
    {
        var file = Story($"{Good}\n\n{Bad}\n");
        var variant = StoryParser.Parse((await Partial(file)).Replace(Bad, "Nope."));

        Assert.Equal(TranslationFailure.BadAnswer, StoryTranslator.Validate(StoryParser.Parse(file), variant, "de"));
    }

    [Theory]
    [InlineData("1,2")]
    [InlineData("9")]
    [InlineData("x")]
    public void Validate_ImpossiblePartialHeader_Fails(string numbers)
    {
        var source = StoryParser.Parse(Story($"{Good}\n\n{Bad}\n"));
        var variant = StoryParser.Parse(
            $"TITLE: Der Fuchs\nAGE: preschool\nLANGUAGE: de\nPARTIAL: {numbers}\n---\n{Good}\n\n{Bad}\n");

        Assert.Equal(TranslationFailure.BadAnswer, StoryTranslator.Validate(source, variant, "de"));
    }

    [Fact]
    public async Task Pick_PartialVariant_NamesOnlyParagraphsStillInTheOriginal()
    {
        var original = StoryParser.Parse(Story($"{Good}\n\n{Bad}\n"));
        var file = (await Partial(Story($"{Good}\n\n{Bad}\n"))).Replace("PARTIAL: 2", "PARTIAL: 1,2");

        var picked = StoryVariants.Pick(original, StoryParser.Parse(file), "de");

        Assert.Equal(StoryTranslation.Machine, picked.Translation);
        Assert.Equal([2], picked.Story.Untranslated);
    }

    [Fact]
    public void Split_OriginalParagraphs_MarkTheirBlocksOnEachPage()
    {
        var words = string.Join(' ', Enumerable.Repeat("word", 30)) + ".";

        var pages = PageSplitter.Split(
            ["short one.", $"{words} {words}", "[art: x]", "last one."], "preschool", new HashSet<int> { 2, 4 });

        Assert.Equal(2, pages.Count);
        Assert.Equal([1], pages[0].OriginalBlocks);
        Assert.Equal([0, 1], pages[1].OriginalBlocks);
    }
}

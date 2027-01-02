using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>#61 with #56: paragraphs left in English change neither scene starts nor pictures.</summary>
public class PartialSceneStartTests
{
    private static readonly string[] Paragraphs =
    [
        "Der Fuchs lief.", "[page]", "The owl flew home.", "Chapter 2", "Der Fuchs schlief."
    ];

    [Fact]
    public void Split_EnglishParagraphsAtSceneStarts_KeepsStartsSceneAndText()
    {
        var plain = PageSplitter.Split(Paragraphs, "preschool");

        var partial = PageSplitter.Split(Paragraphs, "preschool", new HashSet<int> { 3, 4 });

        Assert.Equal(plain.Select(p => p.Text), partial.Select(p => p.Text));
        Assert.Equal(plain.Select(p => p.StartsScene), partial.Select(p => p.StartsScene));
        Assert.Equal([false, true], partial.Select(p => p.StartsScene));
        Assert.Equal([0, 1], partial[1].OriginalBlocks);
    }

    [Fact]
    public void Split_EnglishParagraphCarriedOverAPage_MarksBothPagesButOnlyTheFirstStartsTheScene()
    {
        var sentence = string.Join(' ', Enumerable.Repeat("word", 30)) + ".";

        var pages = PageSplitter.Split(
            ["Kurz.", "[page]", $"{sentence} {sentence}"], "preschool", new HashSet<int> { 3 });

        Assert.Equal([false, true, false], pages.Select(p => p.StartsScene));
        Assert.Equal([[], [0], [0]], pages.Select(p => p.OriginalBlocks.ToArray()));
    }

    [Fact]
    public void Plan_PartialVariant_HasTheSamePicturesAsWithoutTheMarks()
    {
        var body = string.Join("\n\n", Enumerable.Range(1, 40).Select(i =>
            (i % 10 == 0 ? "[page]\n\n" : string.Empty)
            + string.Join(' ', Enumerable.Repeat(i % 2 == 0 ? "owl" : "Fuchs", 100)) + "."));
        var original = StoryParser.Parse($"TITLE: The Fox\nAGE: age15-18\n---\n{body}\n");
        var marked = StoryParser.Parse(
            $"TITLE: Der Fuchs\nAGE: age15-18\nLANGUAGE: de\nPARTIAL: 2\n---\n{body}\n");
        var shown = StoryVariants.Pick(original, marked, "de").Story;

        BookPlan Plan(ParsedStory story) => BookPlanner.Plan(
            StoryCleaner.Clean(story.Body, story.Title).Paragraphs, story.AgeGroup, story.Language, 32);
        var plan = Plan(shown);
        var unmarked = Plan(shown with { Untranslated = [] });

        Assert.Equal([2], shown.Untranslated);
        Assert.Null(plan.Rejection);
        Assert.Equal(unmarked.Pages.Select(p => p.HasPicture), plan.Pages.Select(p => p.HasPicture));
        Assert.Equal(PictureCount.For(unmarked, "age15-18"), PictureCount.For(plan, "age15-18"));
        Assert.Contains(plan.Pages, p => p.StartsScene);
    }
}

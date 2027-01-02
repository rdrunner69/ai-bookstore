using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>#56 order design section 3.1: which page starts a scene ([page] or chapter heading).</summary>
public class SceneStartTests
{
    // Preschool pages hold 40 words.
    private static string Sentences(string prefix, int count) =>
        string.Join(' ', Enumerable.Range(1, count).Select(s =>
            string.Join(' ', Enumerable.Range(1, 10).Select(w => $"{prefix}{s}w{w}")) + "."));

    private static bool[] Starts(params string[] paragraphs) =>
        PageSplitter.Split(paragraphs, "preschool").Select(p => p.StartsScene).ToArray();

    [Fact]
    public void Split_PageBreak_MarksTheFollowingPage() =>
        Assert.Equal([false, true], Starts(Sentences("a", 1), "[page]", Sentences("b", 1)));

    [Theory]
    [InlineData("Chapter 2")]
    [InlineData("CHAPTER IV: The Kite")]
    [InlineData("Kapitel 2")]
    [InlineData("2. Kapitel")]
    public void Split_ChapterHeadingWithItsText_MarksThatPage(string heading) =>
        Assert.Equal([false, true], Starts(Sentences("a", 4), heading, Sentences("b", 2)));

    [Theory]
    [InlineData("Chapter 2")]
    [InlineData("2. Kapitel")]
    public void Split_HeadingAtTheBottomOfAPage_MarksThePageWithTheChapterText(string heading) =>
        Assert.Equal([false, true], Starts(Sentences("a", 3), heading, Sentences("b", 4)));

    [Theory]
    [InlineData("\n")]
    [InlineData(" ")] // StoryCleaner joins single line breaks with a space.
    public void Split_HeadingJoinedToAParagraphOverThePageLimit_IsNotMissed(string join) =>
        Assert.Equal([false, true, false], Starts(Sentences("a", 4), "Chapter 2" + join + Sentences("b", 6)));

    // #74 T3: the "2." of "2. Kapitel" still fits on the page before; the chapter text does not.
    [Theory]
    [InlineData("\n")]
    [InlineData(" ")]
    public void Split_NumberedHeadingJoinedToALongParagraph_MarksThePageWithTheChapterText(string join) =>
        Assert.Equal([false, true, false], Starts(Sentences("a", 3), "2. Kapitel" + join + Sentences("b", 6)));

    // Title, 4 picture pages, the first of 9 text pages and the 2 pages that start a scene.
    [Fact]
    public void PictureCount_Age15WithSceneBreaks_CountsEverySceneStart()
    {
        var paragraphs = Enumerable.Range(1, 13)
            .Select(p => string.Join(' ', Enumerable.Range(1, 200).Select(w => $"p{p}w{w}")) + ".")
            .ToList();
        paragraphs.Insert(8, "Kapitel 2");
        paragraphs.Insert(4, "[page]");

        var plan = BookPlanner.Plan(paragraphs, "age15-18", "en", 16);

        Assert.Null(plan.Rejection);
        var scenes = plan.Pages.Count(p => p.StartsScene);
        Assert.Equal(2, scenes);
        var pictures = plan.Pages.Count(p => p.Kind == BookPageKind.Picture);
        Assert.Equal(1 + pictures + 1 + scenes, PictureCount.For(plan, "age15-18"));
    }
}

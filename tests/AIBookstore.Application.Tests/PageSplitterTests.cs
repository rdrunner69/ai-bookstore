using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

public class PageSplitterTests
{
    private static string[] Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static string Run(string prefix, int count) =>
        string.Join(' ', Enumerable.Range(1, count).Select(i => prefix + i));

    // T5
    [Theory]
    [InlineData("preschool", 40)]
    [InlineData("class1-4", 90)]
    [InlineData("age11-14", 200)]
    [InlineData("age15-18", 300)]
    public void Split_ParagraphsUpToAgeLimit_ShareAPageAndKeepAllWords(string ageGroup, int limit)
    {
        var first = Run("a", limit / 2) + ".";
        var second = Run("b", limit / 2) + ".";
        var third = "c1.";

        var pages = PageSplitter.Split(new[] { first, second, third }, ageGroup);

        Assert.Equal(new[] { 1, 2 }, pages.Select(p => p.Number));
        Assert.Equal(Words(first + " " + second), Words(pages[0].Text));
        Assert.Equal(new[] { "c1." }, Words(pages[1].Text));
    }

    // T6
    [Theory]
    [InlineData(".")]
    [InlineData("!")]
    [InlineData("?")]
    [InlineData(".\"")]
    [InlineData("!\u201D")]
    public void Split_LongParagraph_SplitsAtSentenceEnds(string end)
    {
        var first = Run("a", 25) + end;
        var second = Run("b", 25) + end;

        var pages = PageSplitter.Split(new[] { first + " " + second }, "preschool");

        Assert.Equal(2, pages.Count);
        Assert.Equal(Words(first), Words(pages[0].Text));
        Assert.Equal(Words(second), Words(pages[1].Text));
    }

    // T6, #53: the word limit holds even for one long sentence; no word is lost or moved.
    [Theory]
    [InlineData("preschool", 40)]
    [InlineData("class1-4", 90)]
    [InlineData("age11-14", 200)]
    [InlineData("age15-18", 300)]
    public void Split_OversizedSentence_IsSpreadOverPagesWithinTheLimit(string ageGroup, int limit)
    {
        var longSentence = Run("a", limit + 15) + ".";
        var story = new[] { "Start.", longSentence, "End." };

        var pages = PageSplitter.Split(story, ageGroup);

        Assert.All(pages, p => Assert.True(
            Words(p.Text).Length <= limit, $"Page {p.Number} has {Words(p.Text).Length} words."));
        Assert.Equal(Words(string.Join(' ', story)), pages.SelectMany(p => Words(p.Text)));
    }

    // #74: a sentence longer than a page is cut into words; "2. Kapitel" stays one of them.
    [Fact]
    public void Split_OversizedSentenceWithNumberedChapter_KeepsOrdinalWithKapitel()
    {
        var sentence = Run("a", 39) + " 2. Kapitel " + Run("b", 5) + ".";

        var pages = PageSplitter.Split(new[] { sentence }, "preschool");

        Assert.Equal(2, pages.Count);
        Assert.Equal(Words(Run("a", 39)), Words(pages[0].Text));
        Assert.StartsWith("2. Kapitel ", pages[1].Text);
    }

    // T6
    [Fact]
    public void Split_PageMarker_ForcesBreakAndIsRemoved()
    {
        var pages = PageSplitter.Split(new[] { "The fox ran.", "[page]", "The owl slept." }, "preschool");

        Assert.Equal(new[] { 1, 2 }, pages.Select(p => p.Number));
        Assert.Equal("The fox ran.", pages[0].Text.Trim());
        Assert.Equal("The owl slept.", pages[1].Text.Trim());
    }

    // T5, T7
    [Fact]
    public void Split_ArtLine_DoesNotCountTowardsLimitAndBecomesArtNote()
    {
        var story = Run("a", 40) + ".";

        var pages = PageSplitter.Split(new[] { "[art: a fox by a frozen pond]", story }, "preschool");

        var page = Assert.Single(pages);
        Assert.Equal(story, page.Text.Trim());
        Assert.Equal("a fox by a frozen pond", page.ArtNote);
    }
}

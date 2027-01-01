using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

public class StoryCleanerTests
{
    // T3
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Clean_WrappedLines_JoinsParagraphsAndCollapsesSpaces(string newLine)
    {
        var body = "The   fox ran\nover the  hill.  \n\n\n\nThe owl\nslept.\n".Replace("\n", newLine);

        var result = StoryCleaner.Clean(body, "Night");

        Assert.Equal(new[] { "The fox ran over the hill.", "The owl slept." }, result.Paragraphs);
        Assert.Empty(result.Warnings);
    }

    // T3
    [Fact]
    public void Clean_ArtAndPageLines_StaySeparateParagraphs()
    {
        var body = "The fox ran.\n[art: a fox by a pond]\nIt hid.\n[page]\nThe owl slept.\n";

        var result = StoryCleaner.Clean(body, "Night");

        Assert.Equal(
            new[] { "The fox ran.", "[art: a fox by a pond]", "It hid.", "[page]", "The owl slept." },
            result.Paragraphs);
    }

    // T4
    [Theory]
    [InlineData("10 The Pack of Ragamuffins")]
    [InlineData("1912")]
    [InlineData("The Pack of Ragamuffins")]
    [InlineData("THE PACK OF RAGAMUFFINS.")]
    [InlineData("CHAPTER X")]
    [InlineData("CHAPTER I.]")]
    [InlineData("CHAPTER 12 THE SIZING TOWER")]
    public void Clean_LeadingHeadingLine_IsDropped(string heading)
    {
        var result = StoryCleaner.Clean(heading + "\n\nThe cock spoke to the hen.\n", "The Pack of Ragamuffins");

        Assert.Equal(new[] { "The cock spoke to the hen." }, result.Paragraphs);
    }

    // T4
    [Fact]
    public void Clean_SeveralHeadingLines_AreAllDroppedAndProseIsKept()
    {
        var body = "CHAPTER I\n\nThe Sizing Tower\n\nChapter books were her favourite.\n\nShe read ten of them.\n";

        var result = StoryCleaner.Clean(body, "THE SIZING TOWER");

        Assert.Equal(new[] { "Chapter books were her favourite.", "She read ten of them." }, result.Paragraphs);
    }

    // T4
    [Fact]
    public void Clean_ProjectGutenbergText_AddsOneWarning()
    {
        var result = StoryCleaner.Clean("The fox ran.\n\nProduced for Project Gutenberg.\n", "Night");

        var warning = Assert.Single(result.Warnings);
        Assert.Contains("Project Gutenberg", warning);
        Assert.Equal("The fox ran.", result.Paragraphs[0]);
    }
}

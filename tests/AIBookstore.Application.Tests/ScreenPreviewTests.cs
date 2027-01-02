using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

// #83: guards. The screen preview of a short story must never become a size that can be printed or ordered.
public class ScreenPreviewTests
{
    private static string[] Paragraphs(int count, int words) =>
        Enumerable.Repeat(string.Join(' ', Enumerable.Repeat("word", words - 1)) + " end.", count).ToArray();

    [Theory]
    [InlineData("preschool", 6, 30)]
    [InlineData("class1-4", 12, 60)]
    public void For_StoryTooShortToPrint_ReturnsPreviewAndNoPrintSize(string age, int count, int words)
    {
        var paragraphs = Paragraphs(count, words);

        var preview = ScreenPreview.For(paragraphs, age, "en");

        Assert.Equal(16, preview!.Pages.Count);
        Assert.Empty(BookSizes.Fitting(paragraphs, age, "en"));
        Assert.Null(BookSizes.Automatic(paragraphs, age, "en"));
    }

    [Theory]
    [InlineData("preschool", 20, 40)] // printable
    [InlineData("class1-4", 140, 45)] // too long
    [InlineData("preschool", 1, 39)] // too short even for the screen
    public void For_PrintableTooLongOrTinyStory_ReturnsNull(string age, int count, int words) =>
        Assert.Null(ScreenPreview.For(Paragraphs(count, words), age, "en"));
}

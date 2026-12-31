using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

public class ArtNoteTests
{
    // T7
    [Fact]
    public void Extract_ArtLines_UsesFirstAndRemovesAllFromText()
    {
        var result = ArtNote.Extract("The fox ran.\n[art: a fox by a frozen pond]\n[art: an owl]\nIt hid.");

        Assert.Equal("a fox by a frozen pond", result.ArtNote);
        Assert.Equal(new[] { "The", "fox", "ran.", "It", "hid." },
            result.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // T7
    [Theory]
    [InlineData("The fox ran. It hid.", "The fox ran.")]
    [InlineData("Who is there? Nobody.", "Who is there?")]
    [InlineData("\"Run!\" said the fox.", "\"Run!\"")]
    public void Extract_NoArtLine_UsesFirstSentence(string text, string expected)
    {
        var result = ArtNote.Extract(text);

        Assert.Equal(expected, result.ArtNote);
        Assert.Equal(text, result.Text);
    }

    // T7
    [Fact]
    public void Extract_LongFirstSentence_CutsAtWordBoundaryWithin200()
    {
        // 40 words of 6 letters: character 200 falls inside the 29th word.
        var text = string.Join(' ', Enumerable.Repeat("abcdef", 40)) + ".";

        var result = ArtNote.Extract(text);

        Assert.Equal(string.Join(' ', Enumerable.Repeat("abcdef", 28)), result.ArtNote);
        Assert.Equal(text, result.Text);
    }

    // T7
    [Theory]
    [InlineData("[art: {name} by a pond]\nThe fox ran.")]
    [InlineData("[art: a pond {]\nThe fox ran.")]
    [InlineData("[art: a pond }]\nThe fox ran.")]
    [InlineData("[art: a pond]\n[art: {name}]\nThe fox ran.")]
    public void Extract_BraceInArtLine_ThrowsBraceInArtNote(string text)
    {
        var ex = Assert.Throws<StoryFormatException>(() => ArtNote.Extract(text));

        Assert.Equal(StoryFormatReason.BraceInArtNote, ex.Reason);
    }

    // T7
    [Fact]
    public void Extract_BraceInStoryText_IsAllowed()
    {
        var result = ArtNote.Extract("[art: a pond]\n{name} ran.");

        Assert.Equal("a pond", result.ArtNote);
        Assert.Equal("{name} ran.", result.Text.Trim());
    }
}

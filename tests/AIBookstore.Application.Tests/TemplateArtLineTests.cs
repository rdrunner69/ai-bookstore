using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>Review finding #30 (4): a token in an art note must be rejected when the file is loaded.</summary>
public class TemplateArtLineTests
{
    private static string Template(string artLine) =>
        "TITLE: {name} and the Lantern\nAGE: preschool\nKIND: template\n---\n" +
        artLine + "\n\n{name} found a lantern.\n";

    // #30 T4
    [Theory]
    [InlineData("[art: {name} holding a lantern]")]
    [InlineData("[art: a child holding {his|her|their} lantern]")]
    [InlineData("   [ART: {name} in the snow]")]
    public void Parse_TemplateWithTokenInArtLine_ThrowsBraceInArtNote(string artLine)
    {
        var ex = Assert.Throws<StoryFormatException>(() => StoryParser.Parse(Template(artLine)));

        Assert.Equal(StoryFormatReason.BraceInArtNote, ex.Reason);
    }

    // #30 T4: control, so rejecting every art line does not pass.
    [Fact]
    public void Parse_TemplateWithPlainArtLine_IsAccepted()
    {
        var story = StoryParser.Parse(Template("[art: a child holding a lantern]"));

        Assert.True(story.IsTemplate);
        Assert.Contains("[art: a child holding a lantern]", story.Body);
    }
}

using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

public class StoryParserTests
{
    private const string Valid =
        "TITLE: The Fox\nTAGS: preschool,public-domain\nAGE: preschool\n---\nA fox ran.\nIt hid.\n";

    // T1
    [Theory]
    [InlineData("\n", "")]
    [InlineData("\r\n", "")]
    [InlineData("\n", "\uFEFF")]
    [InlineData("\r\n", "\uFEFF")]
    public void Parse_ValidFile_ReturnsTitleTagsAgeAndBody(string newLine, string bom)
    {
        var story = StoryParser.Parse(bom + Valid.Replace("\n", newLine));

        Assert.Equal("The Fox", story.Title);
        Assert.Equal(new[] { "preschool", "public-domain" }, story.Tags);
        Assert.Equal("preschool", story.AgeGroup);
        Assert.Equal("A fox ran.\nIt hid.", story.Body.ReplaceLineEndings("\n").Trim());
    }

    // T1
    [Fact]
    public void Parse_MissingTags_ReturnsNoTags()
    {
        var story = StoryParser.Parse("TITLE: The Fox\nAGE: class1-4\n---\nA fox ran.\n");

        Assert.Equal("The Fox", story.Title);
        Assert.Equal("class1-4", story.AgeGroup);
        Assert.Empty(story.Tags);
    }

    // T2
    [Fact]
    public void Parse_MultiLineTitle_KeepsFirstNonEmptyTitleLine()
    {
        var story = StoryParser.Parse(
            "TITLE: THE SIZING TOWER\n\n\nAs Dorothy walked along\nTAGS: age15-18\nAGE: age15-18\n---\nBody.\n");

        Assert.Equal("THE SIZING TOWER", story.Title);
        Assert.Equal(new[] { "age15-18" }, story.Tags);
        Assert.Equal("age15-18", story.AgeGroup);
        Assert.Equal("Body.", story.Body.Trim());
    }

    // T2
    [Theory]
    [InlineData("TAGS: a\nAGE: preschool\n---\nBody.\n", StoryFormatReason.MissingTitle)]
    [InlineData("TITLE: T\nTAGS: a\n---\nBody.\n", StoryFormatReason.MissingAge)]
    [InlineData("TITLE: T\nAGE: adults\n---\nBody.\n", StoryFormatReason.MissingAge)]
    [InlineData("TITLE: T\nAGE: preschool\nBody.\n", StoryFormatReason.MissingSeparator)]
    [InlineData("TITLE: T\nAGE: preschool\n---\n  \n\n", StoryFormatReason.EmptyBody)]
    public void Parse_InvalidFile_ThrowsWithReason(string text, StoryFormatReason reason)
    {
        var ex = Assert.Throws<StoryFormatException>(() => StoryParser.Parse(text));

        Assert.Equal(reason, ex.Reason);
    }
}

using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>
/// #56/#57 order-design section 6 (slice T1, tests 2 and 3): the name token is validated per
/// language on load and publish. {name} is the one token; {name:gen} is dropped. An apostrophe
/// directly after {name} is refused in de and allowed in en; a letter or digit directly next to
/// {name} is refused in both.
/// </summary>
public class NameTokenLanguageTests
{
    // T1: a German template keeps the plain token only. The genitive is written without it.
    [Fact]
    public void Parse_GermanTemplateWithPlainToken_IsAccepted()
    {
        var file = "TITLE: Der Ball von {name}\nAGE: class1-4\nKIND: template\n---\n{name} hat einen Ball. "
            + "{Er|Sie|Er} spielt jeden Tag.\n";

        var story = StoryParser.Parse(file);

        Assert.True(story.IsTemplate);
        Assert.Equal("Der Ball von {name}", story.Title);
        Assert.Contains("{name}", story.Body);
    }

    // T2: a letter or digit directly before or after {name} is refused in every language.
    [Theory]
    [InlineData("{name}s ran.")]
    [InlineData("{name}chen ran.")]
    [InlineData("a{name} ran.")]
    [InlineData("1{name} ran.")]
    public void Parse_TemplateWithLetterOrDigitNextToToken_ThrowsBadTemplateToken(string body)
    {
        // Control: a valid template loads.
        var valid = StoryParser.Parse("TITLE: Der Ball\nAGE: class1-4\nKIND: template\n---\nA fox ran.\n");
        Assert.True(valid.IsTemplate);

        var error = Assert.Throws<StoryFormatException>(
            () => StoryParser.Parse($"TITLE: Der Ball\nAGE: class1-4\nKIND: template\n---\n{body}\n"));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T3: {name:gen} is dropped and refused, in the title and in the body.
    [Fact]
    public void Parse_TemplateWithGenitiveToken_ThrowsBadTemplateToken()
    {
        var error = Assert.Throws<StoryFormatException>(
            () => StoryParser.Parse(
                "TITLE: Lenas Ball\nAGE: class1-4\nKIND: template\n---\n{name:gen} Ball ist rot.\n"));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T4: an apostrophe directly after {name} is refused in de.
    [Fact]
    public void Parse_GermanTemplateWithApostropheAfterToken_ThrowsBadTemplateToken()
    {
        var error = Assert.Throws<StoryFormatException>(
            () => StoryParser.Parse(
                "TITLE: {name}’ Ball\nAGE: class1-4\nKIND: template\nLANGUAGE: de\n---\n{name}’ Ball ist rot.\n"));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }
}
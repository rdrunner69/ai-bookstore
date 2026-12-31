using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

public class PersonaliserTests
{
    private const string Sentence =
        "{name} waved. {He is|She is|They are} happy with {his|her|their} kite, and {he|she|they} ran.";

    private static ChildName Name(string input)
    {
        Assert.True(ChildName.TryCreate(input, out var name), "a valid name was rejected");
        return name!;
    }

    private static string Template(string title, string body) =>
        $"TITLE: {title}\nAGE: preschool\nKIND: template\n---\n{body}\n";

    // T12
    [Theory]
    [InlineData(ChildWording.Boy, "Mia waved. He is happy with his kite, and he ran.")]
    [InlineData(ChildWording.Girl, "Mia waved. She is happy with her kite, and she ran.")]
    [InlineData(ChildWording.Neutral, "Mia waved. They are happy with their kite, and they ran.")]
    public void Personalise_Text_ReplacesNameAndWordingTokens(ChildWording wording, string expected)
    {
        var result = Personaliser.Personalise(Sentence, Name("Mia"), wording);

        Assert.Equal(expected, result);
    }

    // T12
    [Fact]
    public void Personalise_AdjacentAndRepeatedTokens_AreAllReplaced()
    {
        var result = Personaliser.Personalise(
            "{name}{name} {he|she|they}{his|her|their}", Name("Mia"), ChildWording.Girl);

        Assert.Equal("MiaMia sheher", result);
    }

    // T12: a pipe outside braces is ordinary text.
    [Fact]
    public void Personalise_PipeOutsideBraces_IsKept()
    {
        var result = Personaliser.Personalise("a | b, {name}|c", Name("Mia"), ChildWording.Boy);

        Assert.Equal("a | b, Mia|c", result);
    }

    // T13
    [Theory]
    [InlineData("{age} ran.")]
    [InlineData("{Name} ran.")]
    [InlineData("{NAME} ran.")]
    [InlineData("{ name } ran.")]
    [InlineData("{} ran.")]
    [InlineData("{he} ran.")]
    [InlineData("{he|she} ran.")]
    [InlineData("{he|she|they|it} ran.")]
    [InlineData("{he||they} ran.")]
    [InlineData("{he| |they} ran.")]
    [InlineData("{he|she|} ran.")]
    [InlineData("{he|{name}|they} ran.")]
    [InlineData("{{name}} ran.")]
    [InlineData("{name ran.")]
    [InlineData("name} ran.")]
    [InlineData("The fox {name} ran }.")]
    [InlineData("A fox ran. {")]
    public void Validate_BadBraceUse_ThrowsBadTemplateToken(string body)
    {
        // Control: valid tokens and a bare pipe pass.
        Personaliser.Validate("{name} and {he|she|they} | done.");

        var error = Assert.Throws<StoryFormatException>(() => Personaliser.Validate(body));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T13: the format is checked when the file is loaded.
    [Theory]
    [InlineData("The Kite", "{age} ran.")]
    [InlineData("The Kite", "{he|she} ran.")]
    [InlineData("The Kite", "{name ran.")]
    [InlineData("{age} and the Kite", "A fox ran.")]
    [InlineData("{name and the Kite", "A fox ran.")]
    public void Parse_TemplateWithBadToken_ThrowsBadTemplateToken(string title, string body)
    {
        var valid = StoryParser.Parse(Template("{name} and the Kite", Sentence));
        Assert.True(valid.IsTemplate);
        Assert.Equal("{name} and the Kite", valid.Title);

        var error = Assert.Throws<StoryFormatException>(
            () => StoryParser.Parse(Template(title, body)));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T13: classics are not templates, so their braces are left alone.
    [Fact]
    public void Parse_BracesInClassic_LoadButTheSameTextAsTemplateDoesNot()
    {
        var classic = StoryParser.Parse("TITLE: Old Tale\nAGE: preschool\n---\nA {sign} stood.\n");
        Assert.False(classic.IsTemplate);
        Assert.Contains("{sign}", classic.Body);

        var error = Assert.Throws<StoryFormatException>(
            () => StoryParser.Parse(Template("Old Tale", "A {sign} stood.")));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T14
    [Fact]
    public void PersonalisePages_Classic_ThrowsNotPersonalisable()
    {
        IReadOnlyList<StoryPage> pages = [new StoryPage(1, "A fox ran.", "A fox ran.")];
        var classic = new ParsedStory("Old Tale", [], "preschool", "A fox ran.");

        // Control: the same pages from a template are accepted.
        var accepted = Personaliser.Personalise(
            classic with { IsTemplate = true }, pages, Name("Mia"), ChildWording.Girl);
        Assert.Equal("A fox ran.", Assert.Single(accepted).Text);

        Assert.Throws<NotPersonalisableException>(
            () => Personaliser.Personalise(classic, pages, Name("Mia"), ChildWording.Girl));
    }

    // T14: page numbers and art notes never depend on the name; only page text does.
    [Fact]
    public void PersonalisePages_TwoNames_ChangeOnlyThePageText()
    {
        var story = new ParsedStory("T", [], "preschool", "unused") { IsTemplate = true };
        IReadOnlyList<StoryPage> pages =
        [
            new StoryPage(1, "{name} ran.", "a fox by a pond"),
            new StoryPage(2, "{He|She|They} hid.", "They hid.")
        ];

        var mia = Personaliser.Personalise(story, pages, Name("Mia"), ChildWording.Girl);
        var leo = Personaliser.Personalise(story, pages, Name("Leo"), ChildWording.Girl);

        Assert.Equal(
            new[] { new StoryPage(1, "Mia ran.", "a fox by a pond"), new StoryPage(2, "She hid.", "They hid.") },
            mia);
        Assert.Equal(
            new[] { new StoryPage(1, "Leo ran.", "a fox by a pond"), new StoryPage(2, "She hid.", "They hid.") },
            leo);
    }

    // T14: art notes taken from the first sentence carry no name and use the neutral option.
    [Theory]
    [InlineData("")]
    [InlineData("[art: ]\n")]
    public void Split_ArtNoteFromFirstSentence_UsesTheChildAndNeutralWording(string artLine)
    {
        const string text = "Then {name} flew {his|her|their} kite. It rose.";
        string[] paragraphs = artLine.Length == 0 ? [text] : [artLine.Trim(), text];

        var page = Assert.Single(PageSplitter.Split(paragraphs, "preschool"));

        Assert.Equal("Then the child flew their kite.", page.ArtNote);
        Assert.Equal(text, page.Text);
    }

    // T14: the 200 character cut applies to the note as it is sent to the image model.
    [Fact]
    public void Split_LongArtNoteWithNames_IsCutAfterReplacingThem()
    {
        var text = string.Join(' ', Enumerable.Repeat("{name}", 40)) + ".";

        var page = Assert.Single(PageSplitter.Split([text], "preschool"));

        Assert.Equal(string.Join(' ', Enumerable.Repeat("the child", 20)), page.ArtNote);
        Assert.Equal(text, page.Text);
    }
}

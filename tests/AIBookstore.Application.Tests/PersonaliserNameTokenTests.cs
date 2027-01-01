using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>
/// #56/#57 order-design section 6 (slice T1, tests 1 to 3).
/// One token: {name}. Replaced everywhere by plain Replace, no inflection, no case change.
/// {name:gen} is dropped. Letter or digit next to {name} is refused; an apostrophe directly
/// after {name} is refused in de and allowed in en.
/// </summary>
public class PersonaliserNameTokenTests
{
    private const string Sentence =
        "{name} waved. {He is|She is|They are} happy with {his|her|their} kite, and {he|she|they} ran.";

    private static ChildName Name(string input)
    {
        Assert.True(ChildName.TryCreate(input, out var name), "a valid name was rejected");
        return name!;
    }

    // T1: {name} in title and body is replaced everywhere. A template is the only place this is
    // defined, so a file with the token in the title and the body is the public entry point.
    [Theory]
    [InlineData("Mia")]
    [InlineData("Max")]
    [InlineData("Hans")]
    [InlineData("Lena")]
    [InlineData("Mary-Ann")]
    [InlineData("李雷")]
    [InlineData("Max Mustermann")]
    public void Personalise_Template_WithTokenInTitleAndBody_ReplacesEveryOccurrence(string name)
    {
        // The file holds the literal token; Parse keeps it and Personalise exchanges it (section 6).
        var file = $"TITLE: {{name}} and the Kite\nAGE: preschool\nKIND: template\n---\n{Sentence}\n";

        var story = StoryParser.Parse(file);
        var parsedName = Name(name);

        var expectedTitle = $"{name} and the Kite";
        // Wording tokens are resolved too: Neutral takes the third option.
        var expectedBody = $"{name} waved. They are happy with their kite, and they ran.";

        Assert.True(story.IsTemplate);
        Assert.Equal("{name} and the Kite", story.Title);
        Assert.Equal(Sentence, story.Body.Trim());

        var pages = PageSplitter.Split(
            StoryCleaner.Clean(story.Body, story.Title).Paragraphs, story.AgeGroup);
        var result = Personaliser.Personalise(story, pages, parsedName, ChildWording.Neutral);
        var title = Personaliser.Personalise(story.Title, parsedName, ChildWording.Neutral);

        Assert.Equal(expectedTitle, title);
        Assert.DoesNotContain("{name}", string.Concat(result.Select(p => p.Text), title));
        Assert.Equal(expectedBody, string.Join("\n", result.Select(p => p.Text).Where(t => t.Contains(name))));
    }

    // T1: plain replacement only. No inflection and no case change: the name comes out exactly.
    [Fact]
    public void Personalise_NameWithDifferentCase_IsNotChangedToMatchTheText()
    {
        var file = "TITLE: The Kite\nAGE: class1-4\nKIND: template\n---\n{name} ran {he|she|they}.\n";

        var story = StoryParser.Parse(file);
        var pages = PageSplitter.Split(
            StoryCleaner.Clean(story.Body, story.Title).Paragraphs, story.AgeGroup);

        var result = Personaliser.Personalise(story, pages, Name("mia"), ChildWording.Neutral);

        Assert.Equal("mia ran they.", Assert.Single(result).Text);
    }

    // T2: a letter or digit directly before or after {name} is refused, in both languages.
    [Theory]
    [InlineData("{name}s ran.")]
    [InlineData("{name}chen ran.")]
    [InlineData("a{name} ran.")]
    [InlineData("1{name} ran.")]
    [InlineData("{name}2 ran.")]
    public void Validate_LetterOrDigitNextToNameToken_ThrowsBadTemplateToken(string body)
    {
        // Control: the same story with separated tokens is accepted.
        Personaliser.Validate("{name} and the {he|she|they} kite ran home.");

        var error = Assert.Throws<StoryFormatException>(() => Personaliser.Validate(body));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T3: {name:gen} is dropped and refused, in both languages.
    [Theory]
    [InlineData("{name:gen} Ball.")]
    [InlineData("{name:gen} und {name} ran.")]
    public void Validate_GenitiveNameToken_ThrowsBadTemplateToken(string body)
    {
        var error = Assert.Throws<StoryFormatException>(() => Personaliser.Validate(body));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T4: an apostrophe directly after {name} is refused in de.
    [Fact]
    public void Validate_ApostropheAfterNameToken_ThrowsInGerman()
    {
        var error = Assert.Throws<StoryFormatException>(
            () => Personaliser.Validate("{name}’ Ball"));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // T5: {name}'s and {name}’s are fine in en.
    [Fact]
    public void Personalise_EnglishPossessiveWithApostrophe_ReplacesNameOnly()
    {
        var result = Personaliser.Personalise(
            "{name}'s ball is red. {name}’s too.", Name("Lena"), ChildWording.Neutral);

        Assert.Equal("Lena's ball is red. Lena’s too.", result);
    }

    // T6: {name} is allowed in the title of a template.
    [Fact]
    public void Parse_TemplateTitleWithToken_IsAccepted()
    {
        var story = StoryParser.Parse("TITLE: {name} and the Kite\nAGE: class1-4\nKIND: template\n---\nA fox ran.\n");

        Assert.True(story.IsTemplate);
        Assert.Equal("{name} and the Kite", story.Title);
    }
}
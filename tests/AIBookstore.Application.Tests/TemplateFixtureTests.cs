using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

// The fixture is a test story, not a real template: those wait for owner approval.
public class TemplateFixtureTests
{
    // T15
    [Theory]
    [InlineData(ChildWording.Boy, "He is", "his", "he")]
    [InlineData(ChildWording.Girl, "She is", "her", "she")]
    [InlineData(ChildWording.Neutral, "They are", "their", "they")]
    public void FixtureTemplate_LoadsAndRendersWithoutBraces(
        ChildWording wording, string subjectIs, string possessive, string subject)
    {
        var file = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "template-lantern.txt"));
        Assert.True(ChildName.TryCreate("Mia", out var name), "a valid name was rejected");

        var story = StoryParser.Parse(file);
        var pages = PageSplitter.Split(StoryCleaner.Clean(story.Body, story.Title).Paragraphs, story.AgeGroup);
        var result = Personaliser.Personalise(story, pages, name!, wording);
        var title = Personaliser.Personalise(story.Title, name!, wording);

        Assert.True(story.IsTemplate);
        Assert.Equal("Mia and the Little Lantern", title);
        Assert.Equal(
            new[]
            {
                $"Mia found a lantern in the snow. {subjectIs} very brave.",
                $"The owl asked Mia to carry {possessive} lamp home.",
                $"At the door, {subject} smiled at the owl."
            },
            result.Select(page => page.Text));
        Assert.Equal(new[] { 1, 2, 3 }, result.Select(page => page.Number));
        Assert.Equal(
            new[]
            {
                "a small lantern on a snowy path",
                "The owl asked the child to carry their lamp home.",
                "a warm red door"
            },
            result.Select(page => page.ArtNote));
        Assert.All(result, page => Assert.DoesNotContain('{', page.Text + page.ArtNote));
        Assert.All(result, page => Assert.DoesNotContain('}', page.Text + page.ArtNote));
    }
}

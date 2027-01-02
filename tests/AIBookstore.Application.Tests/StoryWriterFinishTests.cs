using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3e, design tests 44-48. Testing the Finish method.
public class StoryWriterFinishTests
{
    private static StoryEvent Event(string id) => new(id, "b1", $"Summary-of-{id}.", "p1", ["hero"], 22, "a garden path", [], [], [], [], [], [], []);

    private static StoryDraft Draft(StoryEvent[] events = default) => new(
        new StoryRequest("en", "preschool", "test-genre", 32, []),
        new StoryOutline(
            "The Lantern", "A lantern goes missing.", "Curiosity", 300,
            [
                new Character("hero", "{name}", "hero", "Find it.", ["Trait-hero"], []),
                new Character("friend", "Robin", "friend", "Help.", ["Trait-friend"], []),
                new Character("stranger", "Kim", "other", "Hide.", ["Trait-stranger"], [])
            ],
            [new Place("p1", "Place-garden", ["wet grass"])],
            [], [], [], events),
        [], []);

    // Over 20 words, so two paragraphs pass the planner's 40 word minimum and one does not.
    private static string Good(int number) =>
        $"Paragraph {number} is here. The garden is quiet and the grass is wet. A small light moves slowly by the old gate.";

    private static string Named(int number) => "{name} walks with Robin. " + Good(number);

    private static string GoodGerman(int number)
        => $"Absatz {number} ist hier. Der Garten ist still und das Gras ist nass.";

    private static string Reply(string? paragraph) => JsonSerializer.Serialize(new { paragraph }, Writer.Json);

    private static object Create(ScriptedAi ai) => Writer.Create(ai);

    private static async Task<StoryDraft> Write(object writer, ScriptedAi ai, StoryDraft draft, string paragraph)
    {
        ai.Reply(Reply(paragraph));
        return await Writer.WriteNext(writer, draft);
    }

    // Unwrap the Finish result to its WrittenStory; a missing seam fails the assertion, not the build.
    private static WrittenStory Story(object finish)
    {
        Assert.NotNull(finish);
        Assert.IsType<WrittenStory>(finish);
        return (WrittenStory)finish;
    }

    // 20 events, one paragraph each, are enough text for a 32 page preschool book.
    private static StoryEvent[] Book() => Enumerable.Range(1, 20).Select(i => Event($"e{i}")).ToArray();

    // A draft is complete only when every paragraph slot has been written.
    private static async Task<StoryDraft> Complete(
        object writer, ScriptedAi ai, StoryEvent[] events, Func<int, string>? paragraph = null)
    {
        paragraph ??= Good;
        var draft = Draft(events);
        foreach (var ev in events)
        {
            var n = draft.Paragraphs.Count + 1;
            draft = await Write(writer, ai, draft, paragraph(n));
        }
        return draft;
    }

    // T44: Finish should render the file text, parse it as a template, and include the language.
    [Fact]
    public async Task Finish_CompleteDraft_ParsesAsTemplateWithLanguage()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Complete(writer, ai, Book(), Named);

        var story = Story(await Writer.Finish(writer, draft));

        Assert.Contains("The Lantern", story.FileText);
        Assert.Contains("LANGUAGE: en", story.FileText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("KIND: template", story.FileText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("---", story.FileText);

        // The rendered text must parse as a template in the draft's language.
        var parsed = StoryParser.Parse(story.FileText);
        Assert.Equal("The Lantern", parsed.Title);
        Assert.Equal("en", parsed.Language);
        Assert.True(parsed.IsTemplate);
    }

    // #80 T8: the shop's own stories say so in the header.
    [Fact]
    public async Task Finish_CompleteDraft_HeaderNamesAiBookstoreAsSource()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Complete(writer, ai, [Event("e1"), Event("e2")], Named);

        var story = Story(await Writer.Finish(writer, draft));

        var header = story.FileText.Split('\n').TakeWhile(line => line != "---");
        Assert.Contains("SOURCE: AI Bookstore", header);
    }

    // T45: The rendered text personalises for every wording (name tokens and pronouns).
    [Fact]
    public async Task Finish_Output_PersonalisesForAllWordings()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Complete(writer, ai, Book(), Named);

        var story = Story(await Writer.Finish(writer, draft));

        // The hero is a {name} token; the friend has a fixed name. Both must survive validation.
        Personaliser.Validate(story.FileText);
        Assert.Contains("{name}", story.FileText);
        Assert.Contains("Robin", story.FileText);

        var parsed = StoryParser.Parse(story.FileText);
        Assert.True(ChildName.TryCreate("Mira", out var name));
        foreach (var wording in Enum.GetValues<ChildWording>())
        {
            var page = Assert.Single(Personaliser.Personalise(
                parsed, [new StoryPage(1, parsed.Body, "")], name!, wording));
            Assert.Contains("Mira walks with Robin.", page.Text);
            Assert.DoesNotContain("{", page.Text);
        }
    }

    // T46: Exactly one [art: ...] line per event, and no stray braces in the summaries.
    [Fact]
    public async Task Finish_Art_IsOneLinePerEventWithoutBraces()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        // Braces and brackets in an art note must not reach the rendered line.
        var events = Book();
        events[1] = events[1] with { Art = "a {garden} [path]" };
        var draft = await Complete(writer, ai, events, Named);

        var story = Story(await Writer.Finish(writer, draft));

        var artLines = story.FileText.Split('\n')
            .Where(line => line.StartsWith("[art:", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(20, artLines.Length);
        Assert.All(artLines, line => Assert.Equal("[art: a garden path]", line));

        // No braces anywhere in the rendered text except the name token.
        Assert.DoesNotContain("{", story.FileText.Replace("{name}", string.Empty));
        Assert.Contains("Paragraph 1 is here.", story.FileText);
    }

    // T45 (PR #70 review): a story that never names the child is not personalised, so it must not finish.
    [Fact]
    public async Task Finish_DraftNeverUsesName_ThrowsWithNameReason()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Complete(writer, ai, [Event("e1"), Event("e2")]);

        var thrown = (StoryWritingException)await Writer.Fails(() => Writer.Finish(writer, draft));

        Assert.Contains("name", thrown.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("finish", thrown.Stage);
    }

    // T47: An incomplete draft throws before anything is rendered.
    [Fact]
    public async Task Finish_IncompleteDraft_Throws()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = Draft([Event("e1"), Event("e2")]); // nothing written yet

        var thrown = (StoryWritingException)await Writer.Fails(() => Writer.Finish(writer, draft));
        Assert.Contains("incomplete", thrown.Reason, StringComparison.OrdinalIgnoreCase);
    }

    // T48: When the book planner rejects, the failure carries the planner reason.
    [Fact]
    public async Task Finish_BookRejected_ThrowsWithPlannerReason()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        // One short paragraph against a 32-page plan is far too short: TooShort.
        var draft = await Complete(writer, ai, [Event("e1")], Named);

        var thrown = (StoryWritingException)await Writer.Fails(() => Writer.Finish(writer, draft));
        Assert.Contains("TooShort", thrown.Reason, StringComparison.OrdinalIgnoreCase);
    }
}

using System.Collections;
using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3f, design tests 49-50.
// The design gives no reply shape for the review call, so these tests fix it after ReviewFinding:
//   {"findings":[{"paragraph":<number>,"problem":"<text>"}]}
public class StoryWriterReviewTests
{
    // Over 20 words each, so the two paragraphs pass the planner's 40 word minimum.
    private const string First =
        "{name} walks into the quiet garden. The grass is wet and a small light moves slowly by the old wooden gate.";
    private const string Second =
        "{name} follows the light past the tall hedge. Robin waits there with the lantern and waves with a happy smile.";

    private static StoryEvent Event(string id) =>
        new(id, "b1", $"Summary-of-{id}.", "p1", ["hero"], 22, "a garden path", [], [], [], [], [], [], []);

    // Both paragraphs are written through the real writer; the recorded writing calls are then dropped.
    private static async Task<StoryDraft> WrittenDraft(object writer, ScriptedAi ai)
    {
        var draft = new StoryDraft(
            new StoryRequest("en", "preschool", "test-genre", 16, []),
            new StoryOutline(
                "The Lantern", "A lantern goes missing.", "Curiosity", 300,
                [new Character("hero", "{name}", "hero", "Find it.", ["Trait-hero"], [])],
                [new Place("p1", "Place-garden", ["wet grass"])],
                [], [], [], [Event("e1"), Event("e2")]),
            [], []);

        foreach (var paragraph in new[] { First, Second })
        {
            ai.Reply(JsonSerializer.Serialize(new { paragraph }, Writer.Json));
            draft = await Writer.WriteNext(writer, draft);
        }

        Assert.True(draft.IsComplete);
        ai.Calls.Clear();
        return draft;
    }

    private static (int Paragraph, string Problem)[] Findings(object result) =>
        ((IEnumerable)result).Cast<object>()
            .Select(f => ((int)WritingSeam.Get(f, "Paragraph")!, (string)WritingSeam.Get(f, "Problem")!))
            .ToArray();

    // T49: One review call at temperature 0 returns the model's findings and leaves the text alone.
    [Fact]
    public async Task ReviewAsync_Findings_UsesTemperatureZeroAndKeepsText()
    {
        var ai = new ScriptedAi();
        var writer = Writer.Create(ai);
        var draft = await WrittenDraft(writer, ai);
        ai.Reply(JsonSerializer.Serialize(
            new
            {
                findings = new[]
                {
                    new { paragraph = 1, problem = "The gate is never mentioned again." },
                    new { paragraph = 2, problem = "Robin appears without introduction." }
                }
            },
            Writer.Json));

        var result = await Writer.Review(writer, draft);

        Assert.Equal(
            [(1, "The gate is never mentioned again."), (2, "Robin appears without introduction.")],
            Findings(result));
        var call = Assert.Single(ai.Calls);
        Assert.Equal(0, call.Temperature);
        Assert.Contains("walks into the quiet garden", call.Data);
        Assert.Contains("follows the light past the tall hedge", call.Data);
        Assert.Equal([First, Second], draft.Paragraphs.Select(p => p.Text));
    }

    // T50: Review is best effort: two unreadable replies give one review_unavailable finding, not a failure.
    [Fact]
    public async Task ReviewAsync_UnreadableTwice_ReportsUnavailable()
    {
        var ai = new ScriptedAi();
        var writer = Writer.Create(ai);
        var draft = await WrittenDraft(writer, ai);
        ai.Reply("not json", "");

        var result = await Writer.Review(writer, draft);

        var finding = Assert.Single(Findings(result));
        Assert.Equal("review_unavailable", finding.Problem);
        Assert.Equal(2, ai.Calls.Count);
        Assert.All(ai.Calls, call => Assert.Equal(0, call.Temperature));
        Assert.Equal([First, Second], draft.Paragraphs.Select(p => p.Text));
    }
}

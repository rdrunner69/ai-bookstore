using System.Collections;
using System.Text.Json;
using System.Text.RegularExpressions;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3f, PR #71 review findings, tests T52-T58: a long story reviewed in parts, and the retry.
// Wording fixed by these tests:
//   - each call of a split review says "part <k> of <n>" (any case),
//   - every part but the last says "Do not report open threads" (any case),
//   - the retry says "rejected" and "unreadable_reply", as the outline retry does.
public class StoryWriterReviewPartTests
{
    private const int Count = 40;
    private const int CallLimit = 12_000;
    private const string Empty = """{"findings":[]}""";
    private const string NoThreads = "Do not report open threads";

    // "Marker-7." and "Summary-of-e7." end in a stop, so 7 never matches 17 or 70.
    private static string Text(int number) =>
        $"Marker-{number}. " + string.Concat(Enumerable.Repeat("The small light moves by the gate. ", 25));

    private static StoryDraft Draft(int count, string summaryTail = "") => new(
        new StoryRequest("en", "preschool", "test-genre", 32, []),
        new StoryOutline(
            "The Lantern", "A lantern goes missing.", "Curiosity", 300,
            [new Character("hero", "{name}", "hero", "Find it.", ["Trait-hero"], [])],
            [new Place("p1", "Place-garden", ["wet grass"])],
            [], [], [],
            Enumerable.Range(1, count)
                .Select(i => new StoryEvent(
                    $"e{i}", "b1", $"Summary-of-e{i}.{summaryTail}", "p1", ["hero"], 22, "a garden path",
                    [], [], [], [], [], [], []))
                .ToArray()),
        Enumerable.Range(1, count).Select(i => new WrittenParagraph($"e{i}", 0, Text(i))).ToArray(),
        []);

    private static string Findings(params (int Paragraph, string Problem)[] findings) =>
        JsonSerializer.Serialize(
            new { findings = findings.Select(f => new { paragraph = f.Paragraph, problem = f.Problem }) },
            Writer.Json);

    // Queues the given replies, then enough empty ones for any number of parts.
    private static ScriptedAi Ai(params string[] first)
    {
        var ai = new ScriptedAi();
        ai.Reply(first);
        ai.Reply(Enumerable.Repeat(Empty, Count).ToArray());
        return ai;
    }

    private static async Task<(int Paragraph, string Problem)[]> Review(ScriptedAi ai, StoryDraft draft)
    {
        var result = await Writer.Review(Writer.Create(ai), draft);
        return ((IEnumerable)result).Cast<object>()
            .Select(f => ((int)WritingSeam.Get(f, "Paragraph")!, (string)WritingSeam.Get(f, "Problem")!))
            .ToArray();
    }

    // The paragraph numbers and texts one call carries.
    private static (int Number, string Text)[] Sent(AiCall call)
    {
        using var data = JsonDocument.Parse(call.Data);
        return data.RootElement.GetProperty("paragraphs").EnumerateArray()
            .Select(p => (p.GetProperty("paragraph").GetInt32(), p.GetProperty("text").GetString()!))
            .ToArray();
    }

    private static void AssertSplit(ScriptedAi ai) =>
        Assert.True(ai.Calls.Count >= 3, $"Expected a story split into 3 or more calls, got {ai.Calls.Count}");

    private static void AssertWithinLimit(ScriptedAi ai) =>
        Assert.All(ai.Calls, call => Assert.InRange(call.Instruction.Length + call.Data.Length, 1, CallLimit));

    // T52: Every paragraph goes out exactly once, numbered across the parts, and every call fits.
    [Fact]
    public async Task ReviewAsync_LongStory_SendsEachParagraphOnceWithinLimit()
    {
        var ai = Ai();

        var findings = await Review(ai, Draft(Count));

        Assert.Empty(findings);
        AssertSplit(ai);
        Assert.Equal(
            Enumerable.Range(1, Count).Select(i => (i, Text(i))),
            ai.Calls.SelectMany(Sent));
        AssertWithinLimit(ai);
    }

    // T53: A number that names no paragraph becomes 0; real numbers from any part are kept.
    [Fact]
    public async Task ReviewAsync_NumberOutOfRange_BecomesZero()
    {
        var ai = Ai(
            Findings((0, "zero"), (-1, "negative"), (1, "first")),
            Findings((Count + 1, "past-end"), (Count, "last")));

        var findings = await Review(ai, Draft(Count));

        AssertSplit(ai);
        Assert.Equal(
            [(0, "zero"), (0, "negative"), (1, "first"), (0, "past-end"), (Count, "last")],
            findings);
    }

    // T54: One part unreadable twice costs only that part: the others stay, plus one review_unavailable.
    [Fact]
    public async Task ReviewAsync_OnePartUnreadableTwice_KeepsOtherFindings()
    {
        var ai = Ai(
            Findings((1, "from-part-1")),
            "not json", "",
            Findings((Count, "from-part-3")));

        var findings = await Review(ai, Draft(Count));

        AssertSplit(ai);
        Assert.Equal(
            [(1, "from-part-1"), (Count, "from-part-3"), (0, "review_unavailable")],
            findings);
        // The second part is asked twice, then the review goes on with the third.
        Assert.Equal(ai.Calls[1].Data, ai.Calls[2].Data);
        Assert.NotEqual(ai.Calls[2].Data, ai.Calls[3].Data);
        AssertWithinLimit(ai);
    }

    // T55: Each call says which part of the story it is.
    [Fact]
    public async Task ReviewAsync_LongStory_SaysPartPosition()
    {
        var ai = Ai();

        await Review(ai, Draft(Count));

        AssertSplit(ai);
        var total = ai.Calls.Count;
        for (var index = 0; index < total; index++)
        {
            Assert.Matches(new Regex($@"\bpart {index + 1} of {total}\b", RegexOptions.IgnoreCase), ai.Calls[index].Text);
        }
    }

    // T56: A later part carries the summaries of the events before it, and none of those still to come.
    [Fact]
    public async Task ReviewAsync_LaterPart_CarriesEarlierSummaries()
    {
        var ai = Ai();

        await Review(ai, Draft(Count));

        AssertSplit(ai);
        Assert.DoesNotContain("Summary-of-", ai.Calls[0].Text);
        foreach (var call in ai.Calls.Skip(1))
        {
            var first = Sent(call)[0].Number;
            var last = Sent(call)[^1].Number;
            Assert.Contains("Summary-of-e1.", call.Text);
            Assert.Contains($"Summary-of-e{first - 1}.", call.Text);
            for (var later = last + 1; later <= Count; later++)
            {
                Assert.DoesNotContain($"Summary-of-e{later}.", call.Text);
            }
        }

        AssertWithinLimit(ai);
    }

    // T57: Long summaries are shortened: the latest one is still named, and the call still fits.
    [Fact]
    public async Task ReviewAsync_LongSummaries_StayWithinBound()
    {
        var tail = " " + new string('x', 3_000);
        var ai = Ai();

        await Review(ai, Draft(Count, tail));

        AssertSplit(ai);
        AssertWithinLimit(ai);
        Assert.Equal(Enumerable.Range(1, Count), ai.Calls.SelectMany(Sent).Select(p => p.Number));
        foreach (var call in ai.Calls.Skip(1))
        {
            Assert.Contains($"Summary-of-e{Sent(call)[0].Number - 1}.", call.Text);
            Assert.DoesNotContain(tail, call.Text);
        }
    }

    // T58: A thread may close in a later part, so only the last part may report open threads.
    [Fact]
    public async Task ReviewAsync_LongStory_OnlyLastPartReportsOpenThreads()
    {
        var ai = Ai();

        await Review(ai, Draft(Count));

        AssertSplit(ai);
        Assert.All(
            ai.Calls.SkipLast(1),
            call => Assert.Contains(NoThreads, call.Instruction, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(NoThreads, ai.Calls[^1].Instruction, StringComparison.OrdinalIgnoreCase);
    }

    // T59: The retry after an unreadable reply says why, so the model does not just repeat itself.
    [Fact]
    public async Task ReviewAsync_UnreadableReply_RetryNamesRejectionReason()
    {
        var ai = Ai("not json");

        var findings = await Review(ai, Draft(2));

        Assert.Empty(findings);
        Assert.Equal(2, ai.Calls.Count);
        Assert.Equal(ai.Calls[0].Data, ai.Calls[1].Data);
        Assert.DoesNotContain("rejected", ai.Calls[0].Instruction);
        Assert.StartsWith(ai.Calls[0].Instruction, ai.Calls[1].Instruction);
        Assert.Contains("rejected", ai.Calls[1].Instruction);
        Assert.Contains("unreadable_reply", ai.Calls[1].Instruction);
    }
}

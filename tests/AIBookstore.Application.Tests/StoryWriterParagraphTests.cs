using System.Text.Json;
using System.Text.RegularExpressions;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3d, design tests 31-43. A paragraph reply is {"paragraph": "..."}.
// Drafts with written paragraphs are always made by the writer itself, so no index scheme is assumed.
public class StoryWriterParagraphTests
{
    private static StoryEvent Event(string id, int words = 22) => new(
        id, "b1", $"Summary-of-{id}.", "p1", ["hero", "friend"], words, "a garden path",
        [], [], [], [], [], [], []);

    private static StoryDraft Draft(string language, params StoryEvent[] events) => new(
        new StoryRequest(language, "preschool", "test-genre", 16, []),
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

    private static StoryDraft Draft(params StoryEvent[] events) => Draft("en", events);

    // Twelve English words in two short sentences, different for every number.
    private static string Good(int number) => $"Paragraph {number} is here. The garden is quiet and the grass is wet.";

    private static string GoodGerman(int number)
        => $"Absatz {number} ist hier. Der Garten ist still und das Gras ist nass.";

    private static string Reply(string? paragraph) => JsonSerializer.Serialize(new { paragraph }, Writer.Json);

    // Sentences of nine words each, so only the total is over a limit.
    private static string Long(int sentences) => string.Join(" ",
        Enumerable.Repeat("The small garden is very quiet and green today.", sentences));

    private static object Create(ScriptedAi ai) => Writer.Create(ai);

    private static bool IsComplete(StoryDraft draft) => (bool)WritingSeam.Get(draft, "IsComplete")!;

    private static async Task<StoryDraft> Write(object writer, ScriptedAi ai, StoryDraft draft, string paragraph)
    {
        ai.Reply(Reply(paragraph));
        return await Writer.WriteNext(writer, draft);
    }

    // T31: preschool en, middle paragraph 22.5 words, n = clamp(round(words / 22.5), 1, 3).
    [Theory]
    [InlineData(10, 1)]
    [InlineData(30, 1)]
    [InlineData(40, 2)]
    [InlineData(50, 2)]
    [InlineData(60, 3)]
    [InlineData(105, 3)]
    public async Task WriteNextParagraphAsync_EventWords_GiveOneToThreeSlots(int words, int slots)
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = Draft(Event("e1", words), Event("e2"));

        for (var i = 1; i <= slots + 1; i++)
        {
            Assert.False(IsComplete(draft));
            draft = await Write(writer, ai, draft, Good(i));
        }

        Assert.True(IsComplete(draft));
        Assert.Equal(
            Enumerable.Repeat("e1", slots).Append("e2"),
            draft.Paragraphs.Select(p => p.EventId));
    }

    // T32
    [Fact]
    public async Task WriteNextParagraphAsync_Valid_AddsOneParagraphAndKeepsInput()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var input = Draft(Event("e1"), Event("e2"));

        var first = await Write(writer, ai, input, Good(1));
        var second = await Write(writer, ai, first, Good(2));

        Assert.Empty(input.Paragraphs);
        Assert.Equal(Good(1), Assert.Single(first.Paragraphs).Text);
        Assert.Equal([Good(1), Good(2)], second.Paragraphs.Select(p => p.Text));
        Assert.Equal(["e1", "e2"], second.Paragraphs.Select(p => p.EventId));
        Assert.Empty(second.Warnings);
        Assert.Same(input.Outline, second.Outline);
        Assert.Equal([0.7, 0.7], ai.Calls.Select(c => c.Temperature));
        Assert.All(ai.Calls, c => Assert.Contains("paragraph", c.Schema));
    }

    // T33
    [Fact]
    public async Task WriteNextParagraphAsync_Prompt_OmitsUnknownFacts()
    {
        var draft = Draft(
            Event("e1") with { Learns = [new("friend", "f2")] },
            Event("e2") with { Learns = [new("hero", "f4")] });
        var characters = draft.Outline.Characters
            .Select(c => c.Id switch
            {
                "hero" => c with { KnowsAtStart = ["f1"] },
                "stranger" => c with { KnowsAtStart = ["f3"] },
                _ => c
            }).ToArray();
        draft = draft with
        {
            Outline = draft.Outline with
            {
                Characters = characters,
                Facts =
                [
                    new Fact("f1", "Fact-known-before", true, false),
                    new Fact("f2", "Fact-learned-here", true, false),
                    new Fact("f3", "Fact-of-absent-person", true, false),
                    new Fact("f4", "Fact-learned-later", true, false)
                ]
            }
        };
        var ai = new ScriptedAi();

        await Write(Create(ai), ai, draft, Good(1));

        var prompt = Assert.Single(ai.Calls).Text;
        Assert.Contains("Fact-known-before", prompt);
        Assert.Contains("Fact-learned-here", prompt);
        Assert.DoesNotContain("Fact-of-absent-person", prompt);
        Assert.DoesNotContain("Fact-learned-later", prompt);
    }

    // T33 (PR #70 review, design 7.4): a fact this event only shows is revealed here, so the model needs it.
    [Fact]
    public async Task WriteNextParagraphAsync_Prompt_HasFactsThisEventShows()
    {
        var draft = Draft(
            Event("e1") with { Shows = ["f1"] },
            Event("e2") with { Shows = ["f2"] });
        draft = draft with
        {
            Outline = draft.Outline with
            {
                Facts =
                [
                    new Fact("f1", "Fact-shown-here", true, true),
                    new Fact("f2", "Fact-shown-later", true, true)
                ]
            }
        };
        var ai = new ScriptedAi();

        await Write(Create(ai), ai, draft, Good(1));

        var data = Assert.Single(ai.Calls).Data;
        Assert.Contains("Fact-shown-here", data);
        Assert.DoesNotContain("Fact-shown-later", data);
    }

    // T39 (PR #70 review): German cannot take a suffix or apostrophe on {name}.
    [Theory]
    [InlineData("{name}s Laterne ist weg. Robin sucht im Garten.")]
    [InlineData("{name}'s Laterne ist weg. Robin sucht im Garten.")]
    public Task WriteNextParagraphAsync_GermanNameMisused_Retries(string bad)
        => AssertRejectedThenAccepted(
            Draft("de", Event("e1")), bad, "{name} sucht die Laterne. Robin wartet im Garten.");

    // T39: the English genitive is correct and is kept without a retry.
    [Fact]
    public async Task WriteNextParagraphAsync_EnglishNameGenitive_IsAccepted()
    {
        const string text = "{name}'s lantern is gone. Robin looks in the garden.";
        var ai = new ScriptedAi();

        var draft = await Write(Create(ai), ai, Draft(Event("e1")), text);

        Assert.Single(ai.Calls);
        Assert.Equal(text, Assert.Single(draft.Paragraphs).Text);
    }

    // T34
    [Fact]
    public async Task WriteNextParagraphAsync_Prompt_HasPresentCharactersAndLastTwoParagraphs()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = Draft(Event("e1"), Event("e2"), Event("e3"), Event("e4"), Event("e5"));

        for (var i = 1; i <= 4; i++)
        {
            draft = await Write(writer, ai, draft, Good(i));
        }

        var prompt = ai.Calls[3].Text;
        Assert.Contains("The Lantern", prompt);
        Assert.Contains("A lantern goes missing.", prompt);
        Assert.Contains("Curiosity", prompt);
        Assert.Contains("Trait-hero", prompt);
        Assert.Contains("Trait-friend", prompt);
        Assert.DoesNotContain("Trait-stranger", prompt);
        Assert.Contains("Place-garden", prompt);
        Assert.Contains("Summary-of-e1.", prompt);
        Assert.Contains("Summary-of-e4.", prompt);
        Assert.Contains("Summary-of-e5.", prompt);
        Assert.Contains(Good(2), prompt);
        Assert.Contains(Good(3), prompt);
        Assert.DoesNotContain(Good(1), prompt);
    }

    // T35
    [Fact]
    public async Task WriteNextParagraphAsync_Prompt_ContainsOnlyTheNameToken()
    {
        var ai = new ScriptedAi();

        await Write(Create(ai), ai, Draft(Event("e1")), Good(1));

        var call = Assert.Single(ai.Calls);
        Assert.Contains("{name}", call.Instruction);
        Assert.Contains("{name}", call.Data);
        // Braces around words without quotes or colons are tokens, not JSON.
        Assert.All(Regex.Matches(call.Text, "\\{[^{}\":]+\\}"), m => Assert.Equal("{name}", m.Value));
    }

    // T36
    [Fact]
    public async Task WriteNextParagraphAsync_German_InstructionForbidsPronounsForName()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);

        await Write(writer, ai, Draft("de", Event("e1")), GoodGerman(1));
        await Write(writer, ai, Draft("en", Event("e1")), Good(1));

        Assert.Contains("German", ai.Calls[0].Instruction);
        Assert.Contains("pronoun", ai.Calls[0].Instruction, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("{name}", ai.Calls[0].Instruction);
        Assert.DoesNotContain("pronoun", ai.Calls[1].Instruction, StringComparison.OrdinalIgnoreCase);
    }

    // T37: 60 events with long summaries are far more than fits, so the oldest summaries go first.
    [Fact]
    public async Task WriteNextParagraphAsync_LongStory_PromptStaysUnderLimit()
    {
        var events = Enumerable.Range(1, 60)
            .Select(i => Event($"e{i}") with { Summary = $"Summary-of-e{i}. " + new string('x', 250) })
            .ToArray();
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = Draft(events);

        for (var i = 1; i <= 60; i++)
        {
            draft = await Write(writer, ai, draft, Good(i));
        }

        Assert.All(ai.Calls, c => Assert.InRange(c.Instruction.Length + c.Data.Length, 1, 12_000));
        var last = ai.Calls[^1].Data;
        Assert.Contains("Summary-of-e60.", last);
        Assert.Contains("Summary-of-e59.", last);
        Assert.DoesNotContain("Summary-of-e1.", last);
    }

    // T38: preschool page limit is 40 words in English and 34 in German.
    [Theory]
    [InlineData("en", 6, "54", "40")]
    [InlineData("de", 4, "36", "34")]
    public async Task WriteNextParagraphAsync_OverPageLimit_RetriesWithWordCount(
        string language, int sentences, string words, string limit)
    {
        var german = language == "de";
        var tooLong = german
            ? string.Join(" ", Enumerable.Repeat("Der kleine Garten ist heute sehr still und grün.", sentences))
            : Long(sentences);
        var good = german ? GoodGerman(1) : Good(1);
        var ai = new ScriptedAi();
        ai.Reply(Reply(tooLong), Reply(good));

        var draft = await Writer.WriteNext(Create(ai), Draft(language, Event("e1")));

        Assert.Equal(good, Assert.Single(draft.Paragraphs).Text);
        Assert.Equal(2, ai.Calls.Count);
        Assert.DoesNotContain("too_long", ai.Calls[0].Text);
        Assert.Contains("too_long", ai.Calls[1].Text);
        Assert.Contains(words, ai.Calls[1].Instruction);
        Assert.Contains(limit, ai.Calls[1].Instruction);
        Assert.Equal([0.7, 0.7], ai.Calls.Select(c => c.Temperature));
    }

    // #82: the model is told the hard limit before its first try (22-word event, German preschool: 34 words).
    [Fact]
    public async Task WriteNextParagraphAsync_Prompt_StatesTargetAndWordLimit()
    {
        var ai = new ScriptedAi();

        await Write(Create(ai), ai, Draft("de", Event("e1")), GoodGerman(1));

        var instruction = Assert.Single(ai.Calls).Instruction;
        Assert.Contains("about 22 words", instruction);
        Assert.Contains("never more than 34 words", instruction);
    }

    // #82: Qwen4 went from 72 to 127 words when the retry only listed the fault.
    [Fact]
    public async Task WriteNextParagraphAsync_OverPageLimit_RetryAsksToShorten()
    {
        var ai = new ScriptedAi();
        var tooLong = string.Join(" ", Enumerable.Repeat(GoodGerman(1), 6));
        ai.Reply(Reply(tooLong), Reply(GoodGerman(2)));

        await Writer.WriteNext(Create(ai), Draft("de", Event("e1")));

        var added = ai.Calls[1].Instruction[ai.Calls[0].Instruction.Length..];
        Assert.Contains("Shorten it", added);
        Assert.Contains("at most 34 words", added);
        Assert.Contains("tooLongParagraph", ai.Calls[1].Data);
    }

    // #82: only a text that is sound apart from its length goes back to the model.
    [Fact]
    public async Task WriteNextParagraphAsync_TooLongWithAnotherFault_IsNotResent()
    {
        var ai = new ScriptedAi();
        var bad = "{Anna} waits by the gate. " + Long(6);
        ai.Reply(Reply(bad), Reply(Good(1)));

        await Writer.WriteNext(Create(ai), Draft(Event("e1")));

        var retry = ai.Calls[1];
        Assert.Contains("too_long", retry.Instruction);
        Assert.DoesNotContain("{Anna} waits", retry.Data);
        Assert.DoesNotContain("tooLongParagraph", retry.Instruction);
    }

    // #82: the rejected paragraph must not push the request over the 12,000 character limit.
    [Fact]
    public async Task WriteNextParagraphAsync_RejectedParagraphOverPromptLimit_IsNotResent()
    {
        var ai = new ScriptedAi();
        ai.Reply(Reply(Long(300)), Reply(Good(1)));

        await Writer.WriteNext(Create(ai), Draft(Event("e1")));

        var retry = ai.Calls[1];
        Assert.InRange(retry.Instruction.Length + retry.Data.Length, 1, 12_000);
        Assert.Contains("Shorten it", retry.Instruction);
        Assert.DoesNotContain("tooLongParagraph", retry.Instruction);
        Assert.DoesNotContain("The small garden", retry.Data);
    }

    // #82: dropping what comes last would cut the ending of the event.
    [Fact]
    public async Task WriteNextParagraphAsync_OverPageLimit_RetryKeepsTheEnding()
    {
        var ai = new ScriptedAi();
        ai.Reply(Reply(Long(6)), Reply(Good(1)));

        await Writer.WriteNext(Create(ai), Draft(Event("e1")));

        Assert.Contains("Keep how it starts and how it ends, and drop details.", ai.Calls[1].Instruction);
        Assert.DoesNotContain("only what happens first", ai.Calls[1].Instruction);
    }

    private static async Task AssertRejectedThenAccepted(StoryDraft draft, string bad, string good)
    {
        var ai = new ScriptedAi();
        ai.Reply(Reply(bad), Reply(good));

        var written = await Writer.WriteNext(Create(ai), draft);

        Assert.Equal(2, ai.Calls.Count);
        Assert.Equal(good, written.Paragraphs[^1].Text);
        Assert.NotEqual(ai.Calls[0].Text, ai.Calls[1].Text);
    }

    // T39
    [Theory]
    [InlineData("{He|She|They} opens the gate and waits.")]
    [InlineData("{friend} opens the gate and waits.")]
    [InlineData("{Name} opens the gate and waits.")]
    [InlineData("Robin opens the gate } and waits.")]
    public Task WriteNextParagraphAsync_OtherBraceOrWordingToken_Retries(string bad)
        => AssertRejectedThenAccepted(Draft(Event("e1")), bad, "{name} opens the gate. Robin waits by the old tree.");

    // T40
    [Theory]
    [InlineData("Robin opens the gate.\nRobin waits by the tree.")]
    [InlineData("[page] Robin opens the gate and waits.")]
    [InlineData("[art: a gate] Robin opens the gate and waits.")]
    [InlineData("---")]
    [InlineData("Chapter 2")]
    public Task WriteNextParagraphAsync_MarkerOrLineBreak_Retries(string bad)
        => AssertRejectedThenAccepted(Draft(Event("e1")), bad, Good(1));

    // Hard checks of design 8.2: sentence over 1.5 times the limit (22 > 21), wrong script, wrong language.
    [Theory]
    [InlineData("Robin walks and walks and walks past the gate and the tree and the pond and the shed and the red wall.")]
    [InlineData("Robin opens the gate. Сад очень тихий.")]
    [InlineData("Der Garten ist still und das Gras ist nass. Robin geht nicht mit.")]
    public Task WriteNextParagraphAsync_UnreadableForTheAge_Retries(string bad)
        => AssertRejectedThenAccepted(Draft(Event("e1")), bad, Good(1));

    [Fact]
    public async Task WriteNextParagraphAsync_RepeatedParagraph_Retries()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Write(writer, ai, Draft(Event("e1"), Event("e2")), Good(1));
        ai.Reply(Reply(Good(1)), Reply(Good(2)));

        var written = await Writer.WriteNext(writer, draft);

        Assert.Equal(3, ai.Calls.Count);
        Assert.Equal([Good(1), Good(2)], written.Paragraphs.Select(p => p.Text));
    }

    // T41
    [Theory]
    [InlineData("")]
    [InlineData("Secret-model-output")]
    [InlineData("{}")]
    [InlineData("{\"paragraph\":null}")]
    [InlineData("{\"paragraph\":\"\"}")]
    [InlineData("{\"paragraph\":\"{Secret-model-output}\"}")]
    public async Task WriteNextParagraphAsync_EmptyReplyTwice_ThrowsWithoutStoryText(string reply)
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Write(writer, ai, Draft(Event("e1"), Event("e2")), Good(1));
        ai.Reply(reply, reply);

        var error = await Writer.Fails(() => Writer.WriteNext(writer, draft));

        var failure = Assert.IsType<StoryWritingException>(error);
        Assert.Equal("paragraph", failure.Stage);
        Assert.Equal("e2", failure.EventId);
        Assert.NotNull(failure.ParagraphIndex);
        Assert.Equal(3, ai.Calls.Count);
        Assert.DoesNotContain("Secret-model-output", failure.ToString());
        Assert.DoesNotContain("garden", failure.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Good(1), Assert.Single(draft.Paragraphs).Text);

        // The same draft can be tried again.
        var written = await Write(writer, ai, draft, Good(2));
        Assert.Equal([Good(1), Good(2)], written.Paragraphs.Select(p => p.Text));
    }

    // Design 9: transport errors and cancellation are not attempts.
    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(OperationCanceledException))]
    public async Task WriteNextParagraphAsync_TransportError_PropagatesWithoutRetry(Type kind)
    {
        var thrownByClient = (Exception)Activator.CreateInstance(kind)!;
        var ai = new ScriptedAi();
        ai.Replies.Enqueue(() => throw thrownByClient);
        var writer = Create(ai);

        var thrown = await Record.ExceptionAsync(() => Writer.WriteNext(writer, Draft(Event("e1"))));

        Assert.Same(thrownByClient, thrown);
        Assert.Single(ai.Calls);
    }

    // T42: preschool band is 10 to 35 words in English; a six word paragraph is kept with a warning.
    [Fact]
    public async Task WriteNextParagraphAsync_OutsideAgeBand_AddsWarning()
    {
        var ai = new ScriptedAi();

        var draft = await Write(Create(ai), ai, Draft(Event("e1")), "The gate is open. Robin waits.");

        Assert.Single(ai.Calls);
        Assert.Equal("The gate is open. Robin waits.", Assert.Single(draft.Paragraphs).Text);
        Assert.NotEmpty(draft.Warnings);
        Assert.All(draft.Warnings, w =>
        {
            Assert.Equal("e1", w.EventId);
            Assert.NotNull(w.Paragraph);
        });
    }

    // Design 8.2: a German pronoun next to {name} is a warning only, it may mean someone else.
    [Fact]
    public async Task WriteNextParagraphAsync_GermanPronounNearName_KeepsTextWithWarning()
    {
        const string text = "{name} ruft laut nach Robin. Er wartet still im Garten am Tor.";
        var ai = new ScriptedAi();

        var draft = await Write(Create(ai), ai, Draft("de", Event("e1")), text);

        Assert.Single(ai.Calls);
        Assert.Equal(text, Assert.Single(draft.Paragraphs).Text);
        Assert.Equal("e1", Assert.Single(draft.Warnings).EventId);
    }

    // T43
    [Fact]
    public async Task WriteNextParagraphAsync_CompleteDraft_ThrowsWithoutCall()
    {
        var ai = new ScriptedAi();
        var writer = Create(ai);
        var draft = await Write(writer, ai, Draft(Event("e1")), Good(1));

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Writer.WriteNext(writer, draft));

        Assert.Single(ai.Calls);
    }
}

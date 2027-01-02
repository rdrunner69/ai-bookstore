using System.Collections;
using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3c, design tests 20-30. Reply JSON uses the camelCase names of the records:
// skeleton = {title, premise, theme, characters, places, objects, threads}; one beat = {events, facts}.
public class StoryWriterOutlineTests
{
    private static readonly GenreDefinition TwoBeats = Genre("test-genre", ("b1", 50), ("b2", 50));

    private static GenreDefinition Genre(string id, params (string Id, int Share)[] beats) => new(
        id, ["preschool"], beats.Select(b => new GenreBeat(b.Id, b.Share, $"Guidance-for-{b.Id}.")).ToArray(),
        "Genre-guidance.");

    private static StoryRequest Request(string language = "en", string age = "preschool",
        string genre = "test-genre", int pages = 32, params string[] interests)
        => new(language, age, genre, pages, interests);

    private static string Skeleton(string heroName = "{name}") => JsonSerializer.Serialize(new
    {
        title = "The Lantern",
        premise = "A lantern goes missing.",
        theme = "Curiosity",
        characters = new[]
        {
            Person("hero", heroName, "hero"),
            Person("friend", "Robin", "friend")
        },
        places = new[] { new Place("p1", "Garden", ["wet grass"]) },
        objects = new[] { new StoryObject("key", "Key", null, "p1") },
        threads = new[] { new StoryThread("t1", "Where-is-the-lantern?", false) }
    }, Writer.Json);

    private static Character Person(string id, string name, string role) =>
        new(id, name, role, "Find the lantern.", ["patient"], []);

    private static StoryEvent Event(string id, string beat, int words) => new(
        id, beat, $"Summary-of-{id}.", "p1", ["hero", "friend"], words, "a garden path",
        [], [], [], [], [], [], []);

    private static string Beat(params StoryEvent[] events) => Beat([], events);

    private static string Beat(Fact[] facts, params StoryEvent[] events)
        => JsonSerializer.Serialize(new { events, facts }, Writer.Json);

    // A 32 page preschool book has 700 words and one event holds at most 105, so a beat has four events.
    private static StoryEvent[] Fill(string beat, int words, string prefix) =>
        [Event(prefix + "a", beat, words), Event(prefix + "b", beat, words)];

    private static string First(int words = 88) => Beat(
        [new Fact("f1", "The lantern is gone.", true, false)],
        [Event("e1", "b1", words) with { Learns = [new("hero", "f1")], Shows = ["f1"], Opens = ["t1"] },
         Event("e2", "b1", words), .. Fill("b1", words, "first")]);

    private static string Last(int words = 88) => Beat(
        [Event("e3", "b2", words), Event("e4", "b2", words), .. Fill("b2", words, "last")[..1],
         Event("lastend", "b2", words) with { Closes = ["t1"] }]);

    // Beat 1 in which a character who is absent learns something.
    private static string AbsentLearner() => Beat(
        [new Fact("f1", "The lantern is gone.", true, false)],
        [Event("e1", "b1", 88) with { PresentIds = ["hero"], Learns = [new("friend", "f1")], Opens = ["t1"] },
         Event("e2", "b1", 88), .. Fill("b1", 88, "absent")]);
    private static ScriptedAi Ai(params string[] replies)
    {
        var ai = new ScriptedAi();
        ai.Reply(replies);
        return ai;
    }

    private static async Task<StoryOutline> Create(ScriptedAi ai, StoryRequest request, params GenreDefinition[] genres)
        => Writer.OutlineOf(await Writer.Outline(Writer.Create(ai, genres), request));

    // T20
    [Fact]
    public async Task CreateOutlineAsync_ValidReplies_MakesSkeletonThenOneCallPerBeat()
    {
        var ai = Ai(Skeleton(), First(), Last());

        var draft = await Writer.Outline(Writer.Create(ai, TwoBeats), Request(interests: "animals"));
        var outline = Writer.OutlineOf(draft);

        Assert.Equal(3, ai.Calls.Count);
        Assert.Contains("animals", ai.Calls[0].Text);
        Assert.Contains("Genre-guidance.", ai.Calls[0].Text);
        Assert.Contains("Guidance-for-b1.", ai.Calls[1].Text);
        Assert.Contains("Guidance-for-b2.", ai.Calls[2].Text);
        Assert.Contains("Summary-of-e2.", ai.Calls[2].Text);
        Assert.Contains("Where-is-the-lantern?", ai.Calls[2].Text);
        Assert.Equal("The Lantern", outline.Title);
        Assert.Equal(700, outline.TargetWords);
        Assert.Equal(["e1", "e2", "e3", "e4", "e5", "e6", "e7", "e8"], outline.Events.Select(e => e.Id));
        Assert.Equal(["b1", "b1", "b1", "b1", "b2", "b2", "b2", "b2"], outline.Events.Select(e => e.BeatId));
        Assert.Equal("f1", Assert.Single(outline.Facts).Id);
        Assert.Equal("key", Assert.Single(outline.Objects).Id);
        Assert.Empty((IEnumerable)WritingSeam.Get(draft, "Paragraphs")!);
        Assert.Empty(OutlineValidator.Validate(outline, Request(), TwoBeats));
    }

    // T21
    [Theory]
    [InlineData("en", "preschool", "no-such-genre", 32, "")]
    [InlineData("en", "preschool", "test-genre", 64, "")]
    [InlineData("en", "preschool", "test-genre", 20, "")]
    [InlineData("fr", "preschool", "test-genre", 32, "")]
    [InlineData("en", "adults", "test-genre", 32, "")]
    [InlineData("en", "preschool", "test-genre", 32, "dragons")]
    [InlineData("en", "preschool", "test-genre", 32, "animals,space,music,sport")]
    public async Task CreateOutlineAsync_UnknownGenreOrPageCount_ThrowsWithoutCall(
        string language, string age, string genre, int pages, string interests)
    {
        var ai = new ScriptedAi();
        var writer = Writer.Create(ai, TwoBeats);
        var request = Request(language, age, genre, pages,
            interests.Split(',', StringSplitOptions.RemoveEmptyEntries));

        await Assert.ThrowsAnyAsync<ArgumentException>(() => Writer.Outline(writer, request));

        Assert.Empty(ai.Calls);
    }

    // T5: a 16 page story could never be printed, so it is not written.
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public async Task CreateOutlineAsync_16Pages_ThrowsWithoutCall(string language)
    {
        var ai = new ScriptedAi();
        var writer = Writer.Create(ai, TwoBeats);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => Writer.Outline(writer, Request(language, pages: 16)));

        Assert.Empty(ai.Calls);
    }

    // T22
    [Fact]
    public async Task CreateOutlineAsync_GenreNotForAge_ThrowsWithoutCall()
    {
        var ai = new ScriptedAi();
        var writer = Writer.Create(ai, TwoBeats with { AgeGroups = ["age15-18"] });

        await Assert.ThrowsAnyAsync<ArgumentException>(() => Writer.Outline(writer, Request()));

        Assert.Empty(ai.Calls);
    }

    // T23
    [Fact]
    public async Task CreateOutlineAsync_ReplacedGenreCatalog_UsesItsBeats()
    {
        var genre = Genre("own-genre", ("x1", 20), ("x2", 30), ("x3", 50));
        var ai = Ai(
            Skeleton(),
            Beat(Event("e1", "x1", 70) with { Opens = ["t1"] }, Event("e2", "x1", 70)),
            Beat(Event("e3", "x2", 105), Event("e4", "x2", 105)),
            Beat([Event("e5", "x3", 88), Event("e6", "x3", 88), Event("e7", "x3", 88),
                Event("e8", "x3", 88) with { Closes = ["t1"] }]));
        var outline = await Create(ai, Request(genre: "own-genre"), genre);

        Assert.Equal(4, ai.Calls.Count);
        Assert.Contains("Guidance-for-x1.", ai.Calls[1].Text);
        Assert.Contains("Guidance-for-x2.", ai.Calls[2].Text);
        Assert.Contains("Guidance-for-x3.", ai.Calls[3].Text);
        Assert.Equal(["x1", "x1", "x2", "x2", "x3", "x3", "x3", "x3"], outline.Events.Select(e => e.BeatId));
    }

    // T24: preschool, 32 pages: middle of 500-900 is 700, German is 595.
    [Fact]
    public async Task CreateOutlineAsync_German_TargetIs85Percent()
    {
        var ai = Ai(Skeleton(), First(74), Last(74));

        var outline = await Create(ai, Request("de"), TwoBeats);

        Assert.Equal(595, outline.TargetWords);
        Assert.Equal(3, ai.Calls.Count);
    }

    // T25
    [Fact]
    public async Task CreateOutlineAsync_HeroNameFromModel_IsReplacedByToken()
    {
        var ai = Ai(Skeleton(heroName: "Zebulon"), First(), Last());

        var outline = await Create(ai, Request(), TwoBeats);

        Assert.Equal("{name}", Assert.Single(outline.Characters, c => c.Role == "hero").Name);
        Assert.Equal("Robin", Assert.Single(outline.Characters, c => c.Role == "friend").Name);
        Assert.Equal(3, ai.Calls.Count);
        Assert.All(ai.Calls.Skip(1), call => Assert.DoesNotContain("Zebulon", call.Text));
    }

    // T26
    [Fact]
    public async Task CreateOutlineAsync_InvalidBeatOnce_RetriesWithFault()
    {
        var ai = Ai(Skeleton(), AbsentLearner(), First(), Last());

        var outline = await Create(ai, Request(), TwoBeats);

        Assert.Equal(4, ai.Calls.Count);
        Assert.DoesNotContain("not_present", ai.Calls[1].Text);
        Assert.Contains("not_present", ai.Calls[2].Text);
        Assert.Contains("Guidance-for-b1.", ai.Calls[2].Text);
        Assert.Equal(["e1", "e2", "e3", "e4", "e5", "e6", "e7", "e8"], outline.Events.Select(e => e.Id));
        Assert.Equal(["hero", "friend"], outline.Events[0].PresentIds);
    }

    // T27
    [Fact]
    public async Task CreateOutlineAsync_InvalidTwice_ThrowsWithStage()
    {
        var ai = Ai(Skeleton(), AbsentLearner(), AbsentLearner());
        var writer = Writer.Create(ai, TwoBeats);

        var error = await Writer.Fails(() => Writer.Outline(writer, Request()));

        Assert.Equal(3, ai.Calls.Count);
        Assert.Contains("beat", WritingSeam.Get(error, "Stage")!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lantern", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    // T27: an unreadable or empty reply is a failed attempt too.
    [Theory]
    [InlineData("")]
    [InlineData("Secret-model-output")]
    public async Task CreateOutlineAsync_UnreadableSkeletonTwice_ThrowsWithStage(string reply)
    {
        var ai = Ai(reply, reply);
        var writer = Writer.Create(ai, TwoBeats);

        var error = await Writer.Fails(() => Writer.Outline(writer, Request()));

        Assert.Equal(2, ai.Calls.Count);
        Assert.Contains("skeleton", WritingSeam.Get(error, "Stage")!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Secret-model-output", error.ToString());
    }

    // 3c: beat 2 repeats the ids of beat 1; code gives new ones and the references follow.
    [Fact]
    public async Task CreateOutlineAsync_RepeatedEventAndFactIds_GetNewIds()
    {
        var repeated = Beat(
            [new Fact("f1", "The key is bent.", true, false)],
            [Event("e1", "b2", 88) with { Learns = [new("friend", "f1")], Shows = ["f1"] },
             Event("e2", "b2", 88) with { Uses = [new("friend", "f1")], Closes = ["t1"] },
             .. Fill("b2", 88, "again")]);
        var ai = Ai(Skeleton(), First(), repeated);

        var outline = await Create(ai, Request(), TwoBeats);

        Assert.Equal(3, ai.Calls.Count);
        Assert.Equal(["e1", "e2", "e3", "e4", "e5", "e6", "e7", "e8"], outline.Events.Select(e => e.Id));
        Assert.Equal(["f1", "f2"], outline.Facts.Select(f => f.Id));
        Assert.Equal("The key is bent.", outline.Facts[1].Text);
        Assert.Equal("f1", Assert.Single(outline.Events[0].Learns).FactId);
        Assert.Equal("f2", Assert.Single(outline.Events[4].Learns).FactId);
        Assert.Equal(["f2"], outline.Events[4].Shows);
        Assert.Equal("f2", Assert.Single(outline.Events[5].Uses).FactId);
    }

    // Removes a field, or sets it to null, in the object at the path.
    private static string Damage(string reply, string path, string field, bool asNull)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(reply)!;
        var target = root;
        foreach (var step in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            target = int.TryParse(step, out var index) ? target[index]! : target[step]!;
        }

        var fields = target.AsObject();
        Assert.True(fields.Remove(field), $"No field {field} to damage");
        if (asNull) fields[field] = null;
        return root.ToJsonString();
    }

    // 3c: a null or missing field makes the skeleton unreadable.
    [Theory]
    [InlineData("", "title", true)]
    [InlineData("", "title", false)]
    [InlineData("", "threads", false)]
    [InlineData("characters/1", "want", true)]
    [InlineData("characters/1", "fixedTraits", false)]
    [InlineData("threads/0", "mayStayOpen", false)]
    public async Task CreateOutlineAsync_SkeletonWithNullOrMissingField_IsRejected(
        string path, string field, bool asNull)
    {
        var ai = Ai(Damage(Skeleton(), path, field, asNull), Skeleton(), First(), Last());

        var outline = await Create(ai, Request(), TwoBeats);

        Assert.Equal(4, ai.Calls.Count);
        Assert.Contains("unreadable_reply", ai.Calls[1].Instruction);
        Assert.Equal("The Lantern", outline.Title);
    }

    // 3c: the same for a beat.
    [Theory]
    [InlineData("", "facts", false)]
    [InlineData("events/0", "summary", true)]
    [InlineData("events/0", "words", false)]
    [InlineData("events/1", "usedObjectIds", false)]
    [InlineData("events/0/learns/0", "factId", true)]
    [InlineData("facts/0", "isClue", false)]
    public async Task CreateOutlineAsync_BeatWithNullOrMissingField_IsRejected(
        string path, string field, bool asNull)
    {
        var ai = Ai(Skeleton(), Damage(First(), path, field, asNull), First(), Last());

        var outline = await Create(ai, Request(), TwoBeats);

        Assert.Equal(4, ai.Calls.Count);
        Assert.Contains("unreadable_reply", ai.Calls[2].Instruction);
        Assert.Equal(["e1", "e2", "e3", "e4", "e5", "e6", "e7", "e8"], outline.Events.Select(e => e.Id));
    }

    // T28
    [Fact]
    public async Task CreateOutlineAsync_Calls_UseCreativeTemperature()
    {
        var ai = Ai(Skeleton(), AbsentLearner(), First(), Last());

        await Create(ai, Request(), TwoBeats);

        Assert.Equal([0.7, 0.7, 0.7, 0.7], ai.Calls.Select(c => c.Temperature));
    }

    // T29
    [Fact]
    public async Task CreateOutlineAsync_Cancelled_Propagates()
    {
        using var cancel = new CancellationTokenSource();
        var ai = Ai(Skeleton());
        ai.Replies.Enqueue(() =>
        {
            cancel.Cancel();
            throw new OperationCanceledException(cancel.Token);
        });
        var writer = Writer.Create(ai, TwoBeats);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Writer.Outline(writer, Request(), cancel.Token));

        Assert.Equal(2, ai.Calls.Count);
    }

    // T30
    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task CreateOutlineAsync_TransportError_PropagatesWithoutRetry(Type kind)
    {
        var failure = (Exception)Activator.CreateInstance(kind)!;
        var ai = Ai(Skeleton());
        ai.Replies.Enqueue(() => throw failure);
        var writer = Writer.Create(ai, TwoBeats);

        var thrown = await Record.ExceptionAsync(() => Writer.Outline(writer, Request()));

        Assert.Same(failure, thrown);
        Assert.Equal(2, ai.Calls.Count);
    }

    private sealed class Catalog(GenreDefinition genre) : IStoryGenreCatalog
    {
        public IReadOnlyList<GenreDefinition> Genres => [genre];
        public IReadOnlyList<string> Interests => [];
    }

    // PR #76 review, R4: an event id is printed in warning and failure lines, so code assigns it.
    [Fact]
    public async Task CreateOutlineAsync_ModelChosenEventIds_AreReplacedByCodeAssignedIds()
    {
        var ai = Ai(
            Skeleton(),
            Beat(
                [new Fact("f1", "The lantern is gone.", true, false)],
                [Event("LEAK-one", "b1", 88) with { Learns = [new("hero", "f1")], Shows = ["f1"], Opens = ["t1"] },
                 Event("e9", "b1", 88), .. Fill("b1", 88, "LEAK-first")]),
            Beat([Event("LEAK-one", "b2", 88), Event("LEAK-two", "b2", 88),
                .. Fill("b2", 88, "LEAK-last")[..1], Event("LEAK-end", "b2", 88) with { Closes = ["t1"] }]));
        var outline = await Create(ai, Request(), TwoBeats);

        Assert.Equal(["e1", "e2", "e3", "e4", "e5", "e6", "e7", "e8"], outline.Events.Select(e => e.Id));
    }

    // PR #76 review, R4
    [Fact]
    public async Task CreateOutlineAsync_RejectedBeat_FaultLinesNameCodeAssignedIdsOnly()
    {
        var bad = Beat(Event("LEAK-one", "b1", 1), Event("LEAK-two", "b1", 349));
        var ai = Ai(Skeleton(), bad, bad);
        var reasons = new List<string?>();
        var writer = new StoryWriter(ai, new Catalog(TwoBeats),
            new StoryWriterOptions { AttemptFinished = attempt => reasons.Add(attempt.Reason) });

        var error = await Assert.ThrowsAsync<StoryWritingException>(() => writer.CreateOutlineAsync(Request()));

        var lines = string.Join("\n", reasons.Append(error.Reason).Append(error.EventId));
        Assert.DoesNotContain("LEAK", lines);
        Assert.Contains("(e1)", error.Reason);
    }
}

using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// Fix 1 of the local-model diagnosis: safe, deterministic normalisation before validation.
// preschool/en, 32 pages: target 700, first beat 3/14 = 150 words (135 to 165), one event 10 to 105.
public class StoryWriterNormaliseTests
{
    private static readonly GenreDefinition TwoBeats = new(
        "test-genre", ["preschool"], [new("b1", 3, "Guidance one."), new("b2", 11, "Guidance two.")], "Genre.");

    private sealed class Catalog(GenreDefinition genre) : IStoryGenreCatalog
    {
        public IReadOnlyList<GenreDefinition> Genres => [genre];
        public IReadOnlyList<string> Interests => [];
    }

    private static StoryObject Item(string id, string? owner, string? place) => new(id, "Thing", owner, place);

    private static string Skeleton(params StoryObject[] objects) => JsonSerializer.Serialize(new
    {
        title = "The Lantern",
        premise = "A lantern goes missing.",
        theme = "Curiosity",
        characters = new[]
        {
            new Character("hero", "{name}", "hero", "Find it.", ["patient"], []),
            new Character("friend", "Robin", "friend", "Help.", ["kind"], [])
        },
        places = new[] { new Place("p1", "Garden", ["wet grass"]) },
        objects,
        threads = new[] { new StoryThread("t1", "Where is it?", false) }
    }, Writer.Json);

    private static StoryEvent Event(string beat, int words) => new(
        "x", beat, "Something happens.", "p1", ["hero", "friend"], words, "a garden path",
        [], [], [], [], [], [], []);

    private static string Beat(params StoryEvent[] events) => JsonSerializer.Serialize(
        new { events, facts = new[] { new Fact("f1", "It is gone.", true, false) } }, Writer.Json);

    private static string First(int words = 75) => Beat(
        Event("b1", words) with { Opens = ["t1"] }, Event("b1", words));

    private static string Last(int words = 75) => JsonSerializer.Serialize(new
    {
        events = Enumerable.Range(1, 6).Select(n => Event("b2", words) with { Closes = n == 6 ? ["t1"] : [] }),
        facts = Array.Empty<Fact>()
    }, Writer.Json);

    private static Task<(StoryOutline? Outline, List<string?> Reasons, int Calls)> Run(
        string language, params string[] replies) => Run(TwoBeats, language, replies);

    private static async Task<(StoryOutline? Outline, List<string?> Reasons, int Calls)> Run(
        GenreDefinition genre, string language, params string[] replies)
    {
        var ai = new ScriptedAi();
        ai.Reply(replies);
        var reasons = new List<string?>();
        var writer = new StoryWriter(ai, new Catalog(genre),
            new StoryWriterOptions { AttemptFinished = a => reasons.Add(a.Reason) });
        StoryOutline? outline = null;
        await Record.ExceptionAsync(async () => outline = (await writer.CreateOutlineAsync(
            new StoryRequest(language, "preschool", "test-genre", 32, []))).Outline);
        return (outline, reasons, ai.Calls.Count);
    }

    // The skeleton must pass on the first reply.
    private static async Task<StoryOutline> FromSkeleton(params StoryObject[] objects)
    {
        var run = await Run("en", Skeleton(objects), First(), Last());
        Assert.Null(run.Reasons[0]);
        Assert.Equal(3, run.Calls);
        return run.Outline!;
    }

    // The first beat must pass on the first reply.
    private static async Task<StoryOutline> FromBeat(string beat, string language = "en", int otherWords = 75)
    {
        var run = await Run(language, Skeleton(Item("o1", null, "p1")), beat, Last(otherWords));
        Assert.Null(run.Reasons[1]);
        Assert.Equal(3, run.Calls);
        return run.Outline!;
    }

    // T1
    [Theory]
    [InlineData("", "p1", null, "p1")]
    [InlineData("  ", "p1", null, "p1")]
    [InlineData("friend", "", "friend", null)]
    public async Task CreateOutlineAsync_BlankObjectLocation_BecomesNull(
        string owner, string place, string? expectedOwner, string? expectedPlace)
    {
        var outline = await FromSkeleton(Item("o1", owner, place));

        var item = Assert.Single(outline.Objects);
        Assert.Equal((expectedOwner, expectedPlace), (item.OwnerId, item.PlaceId));
    }

    // T2
    [Fact]
    public async Task CreateOutlineAsync_BlankChangeLocation_BecomesNull()
    {
        var outline = await FromBeat(Beat(
            Event("b1", 75) with { Opens = ["t1"], Changes = [new("o1", "friend", "", false)] },
            Event("b1", 75)));

        var change = Assert.Single(outline.Events[0].Changes);
        Assert.Equal(("friend", (string?)null), (change.OwnerId, change.PlaceId));
    }

    // T3
    [Theory]
    [InlineData("p1", null, null, "p1")]
    [InlineData("p1", "", null, "p1")]
    [InlineData(null, "friend", "friend", null)]
    public async Task CreateOutlineAsync_KnownIdInWrongLocationField_IsMoved(
        string? owner, string? place, string? expectedOwner, string? expectedPlace)
    {
        var outline = await FromSkeleton(Item("o1", owner, place));

        var item = Assert.Single(outline.Objects);
        Assert.Equal((expectedOwner, expectedPlace), (item.OwnerId, item.PlaceId));
    }

    // T4
    [Fact]
    public async Task CreateOutlineAsync_PlaceIdInChangeOwner_MovesToPlaceId()
    {
        var outline = await FromBeat(Beat(
            Event("b1", 75) with { Opens = ["t1"], Changes = [new("o1", "p1", null, false)] },
            Event("b1", 75)));

        var change = Assert.Single(outline.Events[0].Changes);
        Assert.Equal(((string?)null, "p1"), (change.OwnerId, change.PlaceId));
    }

    // T5
    [Fact]
    public async Task CreateOutlineAsync_OwnerAndPlaceBothValid_KeepsOwner()
    {
        var outline = await FromSkeleton(Item("o1", "friend", "p1"));

        var item = Assert.Single(outline.Objects);
        Assert.Equal(("friend", (string?)null), (item.OwnerId, item.PlaceId));
    }

    // T6
    [Fact]
    public async Task CreateOutlineAsync_ChangeWithOwnerAndPlace_KeepsOwner()
    {
        var outline = await FromBeat(Beat(
            Event("b1", 75) with { Opens = ["t1"], Changes = [new("o1", "friend", "p1", false)] },
            Event("b1", 75)));

        var change = Assert.Single(outline.Events[0].Changes);
        Assert.Equal(("friend", (string?)null), (change.OwnerId, change.PlaceId));
    }

    // T22: the owner is unchanged, so the place is what the change is about.
    [Fact]
    public async Task CreateOutlineAsync_ChangeRepeatsOwnerWithNewPlace_KeepsPlace()
    {
        var beat = Beat(
            Event("b1", 75) with { Opens = ["t1"], Changes = [new("o1", "friend", "p1", false)] },
            Event("b1", 75));

        var run = await Run("en", Skeleton(Item("o1", "friend", null)), beat, Last());

        var change = Assert.Single(run.Outline!.Events[0].Changes);
        Assert.Equal(((string?)null, "p1"), (change.OwnerId, change.PlaceId));
    }

    // T23 (guard): both sides differ, so the intent is unknown.
    [Fact]
    public async Task CreateOutlineAsync_ChangeWithNewOwnerAndNewPlace_IsRejected()
    {
        var bad = Beat(
            Event("b1", 75) with { Opens = ["t1"], Changes = [new("o1", "hero", "p1", false)] },
            Event("b1", 75));

        var run = await Run("en", Skeleton(Item("o1", "friend", null)), bad, bad);

        Assert.Null(run.Outline);
        Assert.Equal("object_location (e1)", run.Reasons[^1]);
    }

    // T24 (guard): compared with the state after the earlier change, not with the declaration.
    [Fact]
    public async Task CreateOutlineAsync_EarlierChangeInBeat_IsTheStateComparedWith()
    {
        var beat = Beat(
            Event("b1", 75) with { Opens = ["t1"], Changes = [new("o1", "friend", null, false)] },
            Event("b1", 75) with { Changes = [new("o1", "friend", "p1", false)] });

        var run = await Run("en", Skeleton(Item("o1", null, "p1")), beat, Last());

        var change = Assert.Single(run.Outline!.Events[1].Changes);
        Assert.Equal(((string?)null, "p1"), (change.OwnerId, change.PlaceId));
    }

    // T7 (guard)
    [Fact]
    public async Task CreateOutlineAsync_UnknownLocationId_IsStillRejected()
    {
        var run = await Run("en", Skeleton(Item("o1", "nobody", null)), Skeleton(Item("o1", "nobody", null)));

        Assert.Null(run.Outline);
        Assert.Equal(["unknown_reference", "unknown_reference"], run.Reasons);
    }

    // T8
    [Theory]
    [InlineData("en", "the hero", 75)]
    [InlineData("de", "die Hauptfigur", 64)]
    public async Task CreateOutlineAsync_NameInArt_ReplacedByNeutralNoun(string language, string noun, int words)
    {
        var outline = await FromBeat(
            Beat(
                Event("b1", words) with { Opens = ["t1"], Art = "{name} at the gate, {name} waving" },
                Event("b1", words)),
            language, words);

        Assert.Equal($"{noun} at the gate, {noun} waving", outline.Events[0].Art);
    }

    // T9 (guard): only the name token is replaced.
    [Fact]
    public async Task CreateOutlineAsync_OtherBracesInArt_AreStillRejected()
    {
        var bad = Beat(Event("b1", 75) with { Opens = ["t1"], Art = "a {dragon}" }, Event("b1", 75));

        var run = await Run("en", Skeleton(), bad, bad);

        Assert.Null(run.Outline);
        Assert.Equal("braces (e1)", run.Reasons[^1]);
    }

    // T10
    [Fact]
    public async Task CreateOutlineAsync_ObjectIdInShows_IsRemoved()
    {
        var outline = await FromBeat(Beat(
            Event("b1", 75) with { Opens = ["t1"], Shows = ["o1", "f1"] },
            Event("b1", 75)));

        Assert.Equal(["f1"], outline.Events[0].Shows);
    }

    // T11 (guard): an id that is nothing stays a fault.
    [Fact]
    public async Task CreateOutlineAsync_UnknownIdInShows_IsStillRejected()
    {
        var bad = Beat(Event("b1", 75) with { Opens = ["t1"], Shows = ["f9"] }, Event("b1", 75));

        var run = await Run("en", Skeleton(), bad, bad);

        Assert.Null(run.Outline);
        Assert.Equal("unknown_reference (e1)", run.Reasons[^1]);
    }

    // T12: the sum is rescaled to the budget of 150, keeping the proportions.
    [Theory]
    [InlineData(40, 40, 75, 75)]
    [InlineData(30, 20, 90, 60)]
    [InlineData(100, 150, 60, 90)]
    public async Task CreateOutlineAsync_BeatWordsOffBudget_RescaledToBudget(
        int first, int second, int expectedFirst, int expectedSecond)
    {
        var outline = await FromBeat(Beat(
            Event("b1", first) with { Opens = ["t1"] }, Event("b1", second)));

        Assert.Equal([expectedFirst, expectedSecond], outline.Events.Take(2).Select(e => e.Words));
    }

    // T13
    [Fact]
    public async Task CreateOutlineAsync_EventBelowMinimum_ClampedIntoRange()
    {
        var outline = await FromBeat(Beat(
            Event("b1", 9) with { Opens = ["t1"] }, Event("b1", 70), Event("b1", 70)));

        var words = outline.Events.Take(3).Select(e => e.Words).ToArray();
        Assert.All(words, w => Assert.InRange(w, 10, 105));
        Assert.InRange(words.Sum(), 135, 165);
    }

    // T14 (guard)
    [Fact]
    public async Task CreateOutlineAsync_BeatWordsWithinTolerance_AreUnchanged()
    {
        var outline = await FromBeat(Beat(Event("b1", 70) with { Opens = ["t1"] }, Event("b1", 90)));

        Assert.Equal([70, 90], outline.Events.Take(2).Select(e => e.Words));
    }

    // T25: shares 3 and 46 give a first budget of 42.86 words (39 to 47), as the validator counts it.
    [Fact]
    public async Task CreateOutlineAsync_UnevenShareSumAtUpperLimit_IsUnchanged()
    {
        var uneven = TwoBeats with { Beats = [new("b1", 3, "Guidance one."), new("b2", 46, "Guidance two.")] };
        var last = JsonSerializer.Serialize(new
        {
            events = Enumerable.Range(1, 7).Select(n => Event("b2", 94) with { Closes = n == 7 ? ["t1"] : [] }),
            facts = Array.Empty<Fact>()
        }, Writer.Json);

        var run = await Run(uneven, "en", Skeleton(), Beat(Event("b1", 23) with { Opens = ["t1"] }, Event("b1", 24)), last);

        Assert.Equal([23, 24], run.Outline!.Events.Take(2).Select(e => e.Words));
    }

    // T15 (guard): 17 events of at least 10 words cannot fit in 165.
    [Fact]
    public async Task CreateOutlineAsync_TooManyEventsForBudget_LeavesWordsFault()
    {
        var events = Enumerable.Range(0, 17).Select(_ => Event("b1", 10)).ToArray();
        events[0] = events[0] with { Opens = ["t1"] };

        var run = await Run("en", Skeleton(), Beat(events), Beat(events));

        Assert.Null(run.Outline);
        Assert.Equal("beat_words", run.Reasons[^1]);
    }
}

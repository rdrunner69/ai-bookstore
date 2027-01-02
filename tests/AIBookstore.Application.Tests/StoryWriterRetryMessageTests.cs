using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// Fix 2 of the local-model diagnosis: the retry says what to change, without repeating model-written text.
// Only the text added to the first instruction is judged. preschool/en: beat budget 150 (135 to 165).
public class StoryWriterRetryMessageTests
{
    private const string Secret = "Secret";

    private static readonly GenreDefinition TwoBeats = new(
        "test-genre", ["preschool"], [new("b1", 50, "Guidance one."), new("b2", 50, "Guidance two.")], "Genre.");

    private sealed class Catalog : IStoryGenreCatalog
    {
        public IReadOnlyList<GenreDefinition> Genres => [TwoBeats];
        public IReadOnlyList<string> Interests => [];
    }

    private static string Skeleton(StoryObject? item = null, string friendWant = "Help.", Place? extraPlace = null,
        string placeId = "p1") =>
        JsonSerializer.Serialize(new
        {
            title = "Secret title",
            premise = "Secret premise.",
            theme = "Curiosity",
            characters = new[]
            {
                new Character("hero", "{name}", "hero", "Find it.", ["patient"], []),
                new Character("c2", "Secretname", "friend", friendWant, ["kind"], [])
            },
            places = new[] { new Place(placeId, "Secret garden", ["wet grass"]), extraPlace }.OfType<Place>(),
            objects = item is null ? [] : new[] { item },
            threads = new[] { new StoryThread("t1", "Secret question?", false) }
        }, Writer.Json);

    private static StoryEvent Event(int words = 75) => new(
        "x", "b1", "Secret summary.", "p1", ["hero", "c2"], words, "a garden path",
        [], [], [], [], [], [], []);

    private static string Beat(params StoryEvent[] events) => JsonSerializer.Serialize(
        new { events, facts = new[] { new Fact("f1", "Secret fact.", true, false) } }, Writer.Json);

    // Runs until the writer gives up; returns what the retry added to the prompt.
    private static async Task<(string Added, StoryWritingException Error, List<string?> Reasons)> Rejected(
        params string[] replies)
    {
        var ai = new ScriptedAi();
        ai.Reply(replies);
        var reasons = new List<string?>();
        var writer = new StoryWriter(ai, new Catalog(),
            new StoryWriterOptions { AttemptFinished = a => reasons.Add(a.Reason) });

        var error = await Assert.ThrowsAsync<StoryWritingException>(() => writer.CreateOutlineAsync(
            new StoryRequest("en", "preschool", "test-genre", 16, [])));

        var first = ai.Calls[^2].Instruction;
        var retry = ai.Calls[^1].Instruction;
        Assert.StartsWith(first, retry);
        return (retry[first.Length..], error, reasons);
    }

    private static void Names(string added, params string[] words)
    {
        Assert.All(words, word => Assert.Matches($@"\b{word}\b", added));
        Assert.DoesNotContain(Secret, added, StringComparison.OrdinalIgnoreCase);
    }

    // T16
    [Fact]
    public async Task CreateOutlineAsync_ObjectLocationFault_RetryNamesObjectFieldsAndRule()
    {
        var bad = Skeleton(new StoryObject("o4", "Secret thing", null, null));

        var run = await Rejected(bad, bad);

        Names(run.Added, "o4", "ownerId", "placeId", "null");
    }

    // T17
    [Fact]
    public async Task CreateOutlineAsync_EmptyTextFault_RetryNamesCharacterAndField()
    {
        var bad = Skeleton(friendWant: "");

        var run = await Rejected(bad, bad);

        Names(run.Added, "c2", "want");
    }

    // T18: the unknown value itself is model text and is not echoed.
    [Fact]
    public async Task CreateOutlineAsync_UnknownShowsId_RetryNamesEventFieldAndAllowedIds()
    {
        var bad = Beat(Event() with { Opens = ["t1"], Shows = ["Secret-value"] }, Event());

        var run = await Rejected(Skeleton(), bad, bad);

        Names(run.Added, "e1", "shows", "f1");
    }

    // T19
    [Fact]
    public async Task CreateOutlineAsync_ArtBracesFault_RetryNamesEventAndField()
    {
        var bad = Beat(Event() with { Opens = ["t1"], Art = "a {Secret}" }, Event());

        var run = await Rejected(Skeleton(), bad, bad);

        Names(run.Added, "e1", "art", "braces");
    }

    // T20: one event can hold at most 105 words, so rescaling cannot reach 135.
    [Fact]
    public async Task CreateOutlineAsync_BeatWordsFault_RetryStatesRanges()
    {
        var bad = Beat(Event() with { Opens = ["t1"] });

        var run = await Rejected(Skeleton(), bad, bad);

        Names(run.Added, "words", "135", "165", "10", "105");
    }

    // T22 (guard): only short, plain ids are repeated, as the subject and in an allowed list.
    [Theory]
    [InlineData("zz id with spaces")]
    [InlineData("zz-id-of-twenty-five-char")]
    public async Task CreateOutlineAsync_IdNotPlain_NeverAppearsInRetry(string id)
    {
        var bad = Skeleton(
            new StoryObject(id, "Secret thing", null, "nowhere"),
            extraPlace: new Place(id, "Secret place", ["dark"]));

        var run = await Rejected(bad, bad);

        Assert.Contains("Object (unnamed)", run.Added);
        Assert.Contains("p1", run.Added);
        Assert.DoesNotContain("zz", run.Added);
    }

    // T23: ids exist but none may be repeated, so the list is named instead.
    [Fact]
    public async Task CreateOutlineAsync_AllAllowedIdsFiltered_RetryPointsToTheList()
    {
        var bad = Skeleton(new StoryObject("o1", "Secret thing", null, "nowhere"), placeId: "gärten");

        var run = await Rejected(bad, bad);

        Assert.Contains("placeId is null or an id from your places list", run.Added);
        Assert.DoesNotContain("one of none", run.Added);
        Assert.DoesNotContain("gärten", run.Added);
    }

    // T21 (guard): ids and fields go into the prompt only.
    [Fact]
    public async Task CreateOutlineAsync_FaultWithModelId_ReasonContainsCodesOnly()
    {
        var bad = Skeleton(new StoryObject("zq-model-id", "Secret thing", null, null));

        var run = await Rejected(bad, bad);

        Assert.Equal(["object_location", "object_location"], run.Reasons);
        Assert.Equal("object_location", run.Error.Reason);
        Assert.DoesNotContain("zq-model-id", run.Error.ToString());
    }
}

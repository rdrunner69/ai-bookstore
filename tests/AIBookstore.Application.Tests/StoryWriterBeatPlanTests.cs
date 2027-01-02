using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #82: code plans the threads and supplies the ids, so the model does not have to keep them straight.
public class StoryWriterBeatPlanTests
{
    private sealed class Catalog(string age) : IStoryGenreCatalog
    {
        public IReadOnlyList<GenreDefinition> Genres =>
            [new("test-genre", [age], [new("b1", 50, "Guidance one."), new("b2", 50, "Guidance two.")], "Genre.")];
        public IReadOnlyList<string> Interests => [];
    }

    private static string Skeleton(StoryThread[] threads, Place[]? places = null, StoryObject[]? objects = null) =>
        JsonSerializer.Serialize(new
    {
        title = "A title",
        premise = "A premise.",
        theme = "Curiosity",
        characters = new[] { new Character("hero", "{name}", "hero", "Find it.", ["patient"], []) },
        places = places ?? [new Place("p1", "Garden", ["wet grass"]), new Place("p2", "Shed", ["dusty"])],
        objects = objects ?? [new StoryObject("o1", "Lamp", "hero", null), new StoryObject("o2", "Key", null, "p2")],
        threads
    }, Writer.Json);

    // opens and closes are left out unless given.
    private static string Beat(
        string[]? opens = null, string[]? closes = null, int count = 4, ObjectChange[]? changes = null)
    {
        object Event(string id) => new Dictionary<string, object>
        {
            ["id"] = id, ["beatId"] = "b1", ["summary"] = "Something happens.", ["placeId"] = "p1",
            ["presentIds"] = new[] { "hero" }, ["words"] = 75, ["art"] = "A garden.",
            ["learns"] = Array.Empty<object>(), ["uses"] = Array.Empty<object>(), ["shows"] = Array.Empty<string>(),
            ["usedObjectIds"] = Array.Empty<string>(), ["changes"] = changes ?? []
        };

        var events = Enumerable.Range(1, count).Select(n => Event($"x{n}")).ToArray();
        foreach (var scene in events.Cast<Dictionary<string, object>>())
        {
            if (opens is not null) scene["opens"] = opens;
            if (closes is not null) scene["closes"] = closes;
        }

        return JsonSerializer.Serialize(new { events, facts = Array.Empty<Fact>() }, Writer.Json);
    }

    private static async Task<(StoryOutline Outline, ScriptedAi Ai)> Outline(
        string beat, string age = "preschool", params StoryThread[] threads)
    {
        var ai = new ScriptedAi();
        ai.Reply(Skeleton(threads.Length > 0 ? threads : [new StoryThread("t1", "Where is it?", false)]), beat, beat);
        var writer = new StoryWriter(ai, new Catalog(age));

        var draft = await writer.CreateOutlineAsync(new StoryRequest("en", age, "test-genre", 32, []));

        return (draft.Outline, ai);
    }

    private static string[] Opens(StoryOutline outline) => outline.Events.Select(e => string.Join(",", e.Opens)).ToArray();
    private static string[] Closes(StoryOutline outline) => outline.Events.Select(e => string.Join(",", e.Closes)).ToArray();

    [Fact]
    public async Task CreateOutlineAsync_ModelSendsNoThreadFields_OpensFirstAndClosesLast()
    {
        var (outline, _) = await Outline(Beat(), "preschool",
            new StoryThread("t1", "Where is it?", false), new StoryThread("t2", "Who took it?", false));

        Assert.Equal(["t1,t2", "", "", "", "", "", "", ""], Opens(outline));
        Assert.Equal(["", "", "", "", "", "", "", "t1,t2"], Closes(outline));
    }

    [Fact]
    public async Task CreateOutlineAsync_ModelSendsWrongThreadFields_CodeReplacesThem()
    {
        var (outline, _) = await Outline(Beat(opens: ["t9"], closes: ["t1"]));

        Assert.Equal(["t1", "", "", "", "", "", "", ""], Opens(outline));
        Assert.Equal(["", "", "", "", "", "", "", "t1"], Closes(outline));
    }

    [Fact]
    public async Task CreateOutlineAsync_OldestGroupWithOpenEndingThread_LeavesOneOpen()
    {
        var (outline, _) = await Outline(Beat(count: 12), "age15-18",
            new StoryThread("t1", "Where is it?", false),
            new StoryThread("t2", "Will they meet?", true),
            new StoryThread("t3", "Will it last?", true));

        Assert.Equal([.. Enumerable.Repeat("", 23), "t1,t3"], Closes(outline));
    }

    [Fact]
    public async Task CreateOutlineAsync_OnlyThreadMayStayOpen_ClosesIt()
    {
        var (outline, _) = await Outline(Beat(count: 12), "age15-18", new StoryThread("t1", "Will they meet?", true));

        Assert.Equal([.. Enumerable.Repeat("", 23), "t1"], Closes(outline));
    }

    [Fact]
    public async Task CreateOutlineAsync_SkeletonWithoutPlaces_FailsAtSkeletonStage()
    {
        var skeleton = Skeleton([new StoryThread("t1", "Where is it?", false)], places: [], objects: []);
        var ai = new ScriptedAi();
        ai.Reply(skeleton, skeleton);
        var writer = new StoryWriter(ai, new Catalog("preschool"));

        var failure = await Assert.ThrowsAsync<StoryWritingException>(
            () => writer.CreateOutlineAsync(new StoryRequest("en", "preschool", "test-genre", 32, [])));

        Assert.Equal("skeleton", failure.Stage);
        Assert.Equal(2, ai.Calls.Count);
        Assert.Contains("no_places", ai.Calls[1].Instruction);
    }

    [Theory]
    [InlineData("preschool")]
    [InlineData("class1-4")]
    [InlineData("age11-14")]
    public async Task CreateOutlineAsync_YoungerGroupWithOpenEndingThread_ClosesEveryThread(string age)
    {
        var (outline, _) = await Outline(Beat(count: 12), age,
            new StoryThread("t1", "Where is it?", false), new StoryThread("t2", "Will they meet?", true));

        Assert.Equal("t1,t2", Closes(outline)[^1]);
    }

    [Fact]
    public async Task CreateOutlineAsync_NoObjects_BeatSchemaAllowsNoUseAndNoChange()
    {
        var ai = new ScriptedAi();
        ai.Reply(Skeleton([new StoryThread("t1", "Where is it?", false)], objects: []), Beat(), Beat());

        await new StoryWriter(ai, new Catalog("preschool"))
            .CreateOutlineAsync(new StoryRequest("en", "preschool", "test-genre", 32, []));

        var scene = JsonDocument.Parse(ai.Calls[1].Schema).RootElement
            .GetProperty("properties").GetProperty("events").GetProperty("items").GetProperty("properties");
        Assert.Equal(0, scene.GetProperty("usedObjectIds").GetProperty("maxItems").GetInt32());
        Assert.Equal(0, scene.GetProperty("changes").GetProperty("maxItems").GetInt32());
        Assert.False(scene.GetProperty("usedObjectIds").GetProperty("items").TryGetProperty("enum", out _));
    }

    [Fact]
    public async Task CreateOutlineAsync_DestroyedObject_IsNotListedAsUsable()
    {
        var (_, ai) = await Outline(Beat(changes: [new ObjectChange("o2", null, "p2", true)]));

        var data = JsonDocument.Parse(ai.Calls[2].Data).RootElement;
        Assert.Equal("{}", data.GetProperty("objectsAtPlace").GetRawText());
    }

    private static string[] Ids(JsonElement data, string name) =>
        data.GetProperty(name).EnumerateArray().Select(t => t.GetProperty("id").GetString()!).ToArray();

    [Fact]
    public async Task CreateOutlineAsync_BeatData_NamesThreadsToOpenAndClose()
    {
        var (_, ai) = await Outline(Beat());

        var first = JsonDocument.Parse(ai.Calls[1].Data).RootElement;
        var last = JsonDocument.Parse(ai.Calls[2].Data).RootElement;
        Assert.Equal(["t1"], Ids(first, "threadsToOpen"));
        Assert.Empty(Ids(first, "threadsToClose"));
        Assert.Empty(Ids(last, "threadsToOpen"));
        Assert.Equal(["t1"], Ids(last, "threadsToClose"));
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatData_ListsObjectsByPlaceAndOwner()
    {
        var (_, ai) = await Outline(Beat());

        var data = JsonDocument.Parse(ai.Calls[1].Data).RootElement;
        Assert.Equal("""{"p2":["o2"]}""", data.GetProperty("objectsAtPlace").GetRawText());
        Assert.Equal("""{"hero":["o1"]}""", data.GetProperty("objectsCarried").GetRawText());
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatPrompt_AsksForTheThreadPlanNotForThreadFields()
    {
        var (_, ai) = await Outline(Beat());

        Assert.Contains("raise the questions in threadsToOpen and answer those in threadsToClose", ai.Calls[1].Instruction);
        Assert.DoesNotContain("closes", ai.Calls[1].Instruction);
        Assert.DoesNotContain("\"closes\"", ai.Calls[1].Schema);
        Assert.DoesNotContain("\"opens\"", ai.Calls[1].Schema);
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatSchema_AllowsOnlyDeclaredIds()
    {
        var (_, ai) = await Outline(Beat());

        var scene = JsonDocument.Parse(ai.Calls[1].Schema).RootElement
            .GetProperty("properties").GetProperty("events").GetProperty("items").GetProperty("properties");
        string Allowed(JsonElement field) => field.GetProperty("enum").GetRawText();
        JsonElement Item(string name) => scene.GetProperty(name).GetProperty("items");
        Assert.Equal("""["p1","p2"]""", Allowed(scene.GetProperty("placeId")));
        Assert.Equal("""["hero"]""", Allowed(Item("presentIds")));
        Assert.Equal("""["o1","o2"]""", Allowed(Item("usedObjectIds")));
        Assert.Equal("""["hero"]""", Allowed(Item("learns").GetProperty("properties").GetProperty("characterId")));
        Assert.Equal("""["hero"]""", Allowed(Item("uses").GetProperty("properties").GetProperty("characterId")));
        var change = Item("changes").GetProperty("properties");
        Assert.Equal("""["o1","o2"]""", Allowed(change.GetProperty("objectId")));
        Assert.Equal("""["hero",null]""", Allowed(change.GetProperty("ownerId")));
        Assert.Equal("""["p1","p2",null]""", Allowed(change.GetProperty("placeId")));
    }
}

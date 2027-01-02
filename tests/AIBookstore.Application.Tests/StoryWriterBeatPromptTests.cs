using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #82: what the first beat call tells the model. preschool/en, 16 pages, two equal beats: beat budget 150.
public class StoryWriterBeatPromptTests
{
    private static readonly GenreDefinition TwoBeats = new(
        "test-genre", ["preschool"], [new("b1", 50, "Guidance one."), new("b2", 50, "Guidance two.")], "Genre.");

    private sealed class Catalog : IStoryGenreCatalog
    {
        public IReadOnlyList<GenreDefinition> Genres => [TwoBeats];
        public IReadOnlyList<string> Interests => [];
    }

    private static async Task<string> BeatInstruction(string language = "en")
    {
        var skeleton = JsonSerializer.Serialize(new
        {
            title = "A title",
            premise = "A premise.",
            theme = "Curiosity",
            characters = new[] { new Character("hero", "{name}", "hero", "Find it.", ["patient"], []) },
            places = new[] { new Place("p1", "Garden", ["wet grass"]) },
            objects = Array.Empty<StoryObject>(),
            threads = new[] { new StoryThread("t1", "Where is it?", false) }
        }, Writer.Json);
        var ai = new ScriptedAi();
        ai.Reply(skeleton, "no", "no");

        await Assert.ThrowsAsync<StoryWritingException>(() => new StoryWriter(ai, new Catalog())
            .CreateOutlineAsync(new StoryRequest(language, "preschool", "test-genre", 16, [])));

        return ai.Calls[1].Instruction;
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatPrompt_RequiresLearnsBeforeUses()
    {
        var instruction = await BeatInstruction();

        Assert.Contains("A character may use a fact only if known lists it for that character", instruction);
        Assert.Contains("put it in learns first", instruction);
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatPrompt_ClosesOnlyOpenedThreads()
    {
        var instruction = await BeatInstruction();

        Assert.Contains("closes lists only threads that are in openThreads or in opens", instruction);
        Assert.Contains("Unless lastBeat is true, close a thread only when it is answered", instruction);
    }

    [Theory]
    [InlineData("en", "the hero")]
    [InlineData("de", "die Hauptfigur")]
    public async Task CreateOutlineAsync_BeatPrompt_ForbidsNameInArt(string language, string noun)
    {
        var instruction = await BeatInstruction(language);

        Assert.Contains($"Call the hero \"{noun}\" in art", instruction);
        Assert.Contains("never write {name} or braces in art", instruction);
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatPrompt_ShowsListsFactIdsOnly()
    {
        var instruction = await BeatInstruction();

        Assert.Contains("shows lists fact ids only, never object ids", instruction);
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatPrompt_StatesHowAnObjectChanges()
    {
        var instruction = await BeatInstruction();

        Assert.Contains("changes is empty unless an object moves", instruction);
        Assert.Contains("set ownerId or placeId and set the other to null", instruction);
    }

    [Fact]
    public async Task CreateOutlineAsync_BeatPrompt_StatesEventCountAndBudget()
    {
        var instruction = await BeatInstruction();

        Assert.Contains("Write 2 to 6 events. Their words add up to 150; each has 10 to 105 words.", instruction);
    }

    // tests end
}

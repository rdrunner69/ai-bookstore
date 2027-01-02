using System.Linq.Expressions;
using System.Text.Json;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

// #65 slice 3f, design section 13, logging. StoryWriterOptions.AttemptFinished and StoryAttempt do not
// exist yet, so they are reached by reflection.
public class StoryWriterAttemptTests
{
    private const string First =
        "{name} walks into the quiet garden. The grass is wet and a small light moves slowly by the old wooden gate.";

    private sealed class NoGenres : IStoryGenreCatalog
    {
        public IReadOnlyList<GenreDefinition> Genres { get; } =
            [new("test-genre", ["preschool"], [new("b1", 100, "Guidance.")], "Genre.")];
        public IReadOnlyList<string> Interests => [];
    }

    private static readonly StoryRequest Request = new("en", "preschool", "test-genre", 32, []);

    private static StoryDraft Draft() => new(
        Request,
        new StoryOutline(
            "The Lantern", "A lantern goes missing.", "Curiosity", 300,
            [new Character("hero", "{name}", "hero", "Find it.", ["patient"], [])],
            [new Place("p1", "Garden", ["wet grass"])],
            [], [], [],
            [new StoryEvent("e1", "b1", "Summary.", "p1", ["hero"], 22, "a garden path", [], [], [], [], [], [], [])]),
        [], []);

    private static StoryWriter Create(ScriptedAi ai, List<object> reported)
    {
        var property = typeof(StoryWriterOptions).GetProperty("AttemptFinished");
        Assert.True(property is not null, "Missing seam: StoryWriterOptions.AttemptFinished");
        var attempt = property!.PropertyType.GetGenericArguments().Single();
        var value = Expression.Parameter(attempt, "a");
        var add = Expression.Call(
            Expression.Constant(reported), typeof(List<object>).GetMethod("Add")!,
            Expression.Convert(value, typeof(object)));
        var options = new StoryWriterOptions();
        property.SetValue(options, Expression.Lambda(property.PropertyType, add, value).Compile());
        return new StoryWriter(ai, new NoGenres(), options);
    }

    private static (string Stage, int Attempt, string? Reason)[] Read(List<object> reported) =>
        reported.Select(a => (
            (string)WritingSeam.Get(a, "Stage")!,
            (int)WritingSeam.Get(a, "Attempt")!,
            (string?)WritingSeam.Get(a, "Reason"))).ToArray();

    private static string Paragraph() => JsonSerializer.Serialize(new { paragraph = First }, Writer.Json);

    // T1
    [Fact]
    public async Task AttemptFinished_RejectedThenAccepted_ReportsBothWithStageAndReason()
    {
        var ai = new ScriptedAi();
        var reported = new List<object>();
        var writer = Create(ai, reported);
        ai.Reply("not json", Paragraph());

        await writer.WriteNextParagraphAsync(Draft());

        Assert.Equal(
            [("paragraph", 1, "unreadable_reply"), ("paragraph", 2, (string?)null)], Read(reported));
        Assert.All(reported, a => Assert.True((TimeSpan)WritingSeam.Get(a, "Duration")! >= TimeSpan.Zero));

        reported.Clear();
        ai.Reply("not json", "not json");
        await Assert.ThrowsAsync<StoryWritingException>(() => writer.CreateOutlineAsync(Request));
        Assert.Equal(
            [("skeleton", 1, "unreadable_reply"), ("skeleton", 2, "unreadable_reply")], Read(reported));
    }

    // T2
    [Fact]
    public async Task AttemptFinished_ParagraphAndReview_ReportStage()
    {
        var ai = new ScriptedAi();
        var reported = new List<object>();
        var writer = Create(ai, reported);
        ai.Reply(Paragraph(), "not json", """{"findings":[]}""");

        var draft = await writer.WriteNextParagraphAsync(Draft());
        await writer.ReviewAsync(draft);

        Assert.Equal(
            [("paragraph", 1, (string?)null), ("review", 1, "unreadable_reply"), ("review", 2, (string?)null)],
            Read(reported));
    }

    // T3
    [Fact]
    public async Task AttemptFinished_TransportError_ReportsNothing()
    {
        var ai = new ScriptedAi();
        var reported = new List<object>();
        var writer = Create(ai, reported);
        ai.Replies.Enqueue(() => throw new HttpRequestException("down"));

        await Assert.ThrowsAsync<HttpRequestException>(() => writer.WriteNextParagraphAsync(Draft()));

        Assert.Empty(reported);
    }
}

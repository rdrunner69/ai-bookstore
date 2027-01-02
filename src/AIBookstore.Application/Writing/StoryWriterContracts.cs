using System.Text.Json.Serialization;

namespace AIBookstore.Application.Writing;

// Design section 5.
public interface IStoryWriter
{
    // Skeleton call, then one call per genre beat. Returns a validated outline.
    Task<StoryDraft> CreateOutlineAsync(StoryRequest request, CancellationToken ct = default);

    // Writes exactly the next unwritten paragraph and returns a new draft. The input is not changed.
    Task<StoryDraft> WriteNextParagraphAsync(StoryDraft draft, CancellationToken ct = default);

    // Temperature 0. Findings are warnings for the human reviewer; text is not changed.
    Task<IReadOnlyList<ReviewFinding>> ReviewAsync(StoryDraft draft, CancellationToken ct = default);

    // Renders a complete draft as a template story with its book plan.
    Task<WrittenStory> Finish(StoryDraft draft, CancellationToken ct = default);
}

public interface IStoryGenreCatalog
{
    IReadOnlyList<GenreDefinition> Genres { get; }
    IReadOnlyList<string> Interests { get; }
}

public sealed record StoryWriterOptions
{
    public double CreativeTemperature { get; init; } = 0.7;

    // Called once per model reply; a transport error or cancellation reports nothing.
    public Action<StoryAttempt>? AttemptFinished { get; init; }
}

// Reason is the fault codes, null when the reply was accepted. No prompt, story or reply text.
public sealed record StoryAttempt(string Stage, int Attempt, string? Reason, TimeSpan Duration);

public sealed record StoryDraft(
    StoryRequest Request,
    StoryOutline Outline,
    IReadOnlyList<WrittenParagraph> Paragraphs,
    IReadOnlyList<StoryWarning> Warnings)
{
    public bool IsComplete => Paragraphs.Count >= ParagraphCount;

    // How many paragraphs the finished story has.
    [JsonIgnore]
    public int ParagraphCount => ParagraphSlots.For(Request, Outline).Count;
}

public sealed record WrittenParagraph(string EventId, int Index, string Text);

// Paragraph counts from 1; 0 means the story as a whole.
public sealed record ReviewFinding(int Paragraph, string Problem);

// The codes are defined with the paragraph checks (slice 3d).
public enum StoryWarningCode
{
    OutsideAgeBand,
    LongSentence,
    LongMeanSentence,
    HardToRead,
    PronounNearName
}

public sealed record StoryWarning(StoryWarningCode Code, string? EventId, int? Paragraph);

// Carries fault codes, ids and a place only: no story text and no model output.
public sealed class StoryWritingException : Exception
{
    public StoryWritingException(string reason, string stage, string? eventId = null, int? paragraphIndex = null)
        : base($"Story writing failed at {stage}: {reason}")
    {
        Reason = reason;
        Stage = stage;
        EventId = eventId;
        ParagraphIndex = paragraphIndex;
    }

    public string Reason { get; }
    public string Stage { get; }
    public string? EventId { get; }
    public int? ParagraphIndex { get; }
}

namespace AIBookstore.Application.Stories;

/// <summary>A language model that answers with JSON. Implementations stay on this machine.</summary>
public interface IAiClient
{
    // False for a model that refuses the parameter; a caller that can do without then passes 0.
    bool AcceptsTemperature => true;

    // Temperature 0..2. A client that cannot vary it refuses instead of silently ignoring it.
    Task<string> CompleteJsonAtAsync(
        string instruction, string data, string schema, double temperature, CancellationToken ct = default)
        => temperature == 0
            ? CompleteJsonAsync(instruction, data, schema, ct)
            : throw new NotSupportedException("This AI client has a fixed temperature.");

    /// <param name="instruction">What the model has to do.</param>
    /// <param name="data">Untrusted text, kept apart from the instruction.</param>
    /// <param name="schema">JSON schema of the answer.</param>
    Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default);
}

public interface ITemplateProposalService
{
    /// <summary>Writes an unapproved name-template draft for a story. Nothing is published.</summary>
    Task<TemplateProposal> ProposeAsync(string storyKey, string protagonist, CancellationToken ct = default);
}

/// <summary>
/// One proposed edit, naming words instead of positions. Without a context it is the name edit
/// (every whole-word match); with one, it is a single word inside that fragment.
/// </summary>
public sealed record TemplateEdit(string Original, string Token, string? Context = null, int? Occurrence = null);

public enum TemplateWarningCode
{
    NameLeft,
    GenderedWordLeft,
    GermanNeutralForm,
    GenitiveName,
    NeuterReference
}

/// <summary>Something the editor must look at.</summary>
public sealed record TemplateWarning(TemplateWarningCode Code, int Count);

/// <summary>An edit that was not applied, and why. It quotes story and model text: never log it.</summary>
public sealed record SkippedEdit(TemplateEdit Edit, TemplateProposalReason Reason);

/// <summary>The body with the good edits applied. Both lists are in the model's order.</summary>
public sealed record TemplateApplication(
    string Template,
    IReadOnlyList<TemplateEdit> Applied,
    IReadOnlyList<SkippedEdit> Skipped);

public sealed record TemplateProposal(
    string DraftId,
    IReadOnlyList<TemplateEdit> Edits,
    IReadOnlyList<TemplateWarning> Warnings,
    IReadOnlyList<SkippedEdit> Skipped);

public enum TemplateProposalReason
{
    InvalidResponse,
    NoNameReplaced,
    TooManyEdits,
    ContextNotFound,
    AmbiguousContext,
    OriginalNotInContext,
    AmbiguousOccurrence,
    OccurrenceMismatch,
    OverlappingSpans,
    BadToken,
    NotReplaceable,
    ProtagonistNotFound,
    BraceInSource,
    DraftExists
}

// Carries a reason only: no story text, names or model output.
public sealed class TemplateProposalException : Exception
{
    public TemplateProposalException(TemplateProposalReason reason)
        : base($"Template proposal refused: {reason}")
    {
        Reason = reason;
    }

    public TemplateProposalReason Reason { get; }
}

public enum AiProviderError
{
    KeyRejected,
    UsageLimit,
    Failed
}

// A model provider that cannot answer. The message is for the person running the tool: no story text.
public sealed class AiProviderException : Exception
{
    public AiProviderException(AiProviderError reason, string message)
        : base(message)
    {
        Reason = reason;
    }

    public AiProviderError Reason { get; }
}

public sealed class StoryNotFoundException : Exception
{
    public StoryNotFoundException()
        : base("Story not found.")
    {
    }
}

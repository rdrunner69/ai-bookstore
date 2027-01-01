namespace AIBookstore.Application.Stories;

/// <summary>A language model that answers with JSON. Implementations stay on this machine.</summary>
public interface IAiClient
{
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

public sealed record TemplateEdit(int Offset, string Original, string Token, string Reason);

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

public sealed record TemplateProposal(
    string DraftId,
    IReadOnlyList<TemplateEdit> Edits,
    IReadOnlyList<TemplateWarning> Warnings);

public enum TemplateProposalReason
{
    InvalidResponse,
    NoNameReplaced,
    OffsetOutOfRange,
    OriginalMismatch,
    OverlappingSpans,
    NotAWholeWord,
    SpanInArtNote,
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

public sealed class StoryNotFoundException : Exception
{
    public StoryNotFoundException()
        : base("Story not found.")
    {
    }
}

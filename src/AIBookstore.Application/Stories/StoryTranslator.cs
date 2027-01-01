namespace AIBookstore.Application.Stories;

public enum TranslationFailure
{
    BadAnswer,
    Empty,
    Truncated,
    Untranslated,
    TokensChanged,
    ForeignScript
}

public sealed class StoryTranslationException : Exception
{
    public StoryTranslationException(TranslationFailure reason)
        : base($"Translation refused: {reason}")
    {
        Reason = reason;
    }

    public TranslationFailure Reason { get; }
}

/// <summary>Turns a story file into its variant in another language, paragraph by paragraph.</summary>
public sealed class StoryTranslator
{
    /// <summary>The most source words sent in one request.</summary>
    public const int ChunkWords = 250;

    private readonly IAiClient _ai;

    public StoryTranslator(IAiClient ai) => _ai = ai;

    public Task<string> TranslateAsync(string storyText, string language, CancellationToken ct = default) =>
        throw new NotImplementedException();
}

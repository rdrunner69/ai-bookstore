namespace AIBookstore.Application.Stories;

public enum StoryFormatReason
{
    MissingTitle,
    MissingAge,
    MissingSeparator,
    EmptyBody,
    BraceInArtNote
}

public sealed class StoryFormatException : Exception
{
    public StoryFormatException(StoryFormatReason reason)
        : base($"Story format error: {reason}")
    {
        Reason = reason;
    }

    public StoryFormatReason Reason { get; }
}

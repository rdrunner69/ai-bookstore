namespace AIBookstore.Application.Stories;

/// <summary>How the shown text of a story relates to the language that was asked for.</summary>
public enum StoryTranslation
{
    /// <summary>The story was written in that language.</summary>
    Original,

    /// <summary>There is no usable variant: the original is shown instead.</summary>
    Fallback,

    /// <summary>A machine translation nobody has reviewed.</summary>
    Machine,

    /// <summary>A translation a person has approved.</summary>
    Reviewed
}

public sealed record LocalisedStory(ParsedStory Story, StoryTranslation Translation);

/// <summary>Chooses between a story and its variant in another language.</summary>
public static class StoryVariants
{
    public static LocalisedStory Pick(ParsedStory original, ParsedStory? variant, string language) =>
        new(original, StoryTranslation.Fallback);
}

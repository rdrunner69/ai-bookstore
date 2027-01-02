using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

/// <summary>Everything on a product page is derived from the story file.</summary>
/// <param name="Sample">The first book page, without a name.</param>
public sealed record ProductViewModel(
    string Id,
    string Title,
    string AgeGroup,
    bool IsDraft,
    IReadOnlyList<string> Tags,
    int WordCount,
    string Sample,
    BookOptions Options)
{
    /// <summary>Too short for a printed book, but it has the screen preview.</summary>
    public bool TooShortForPrint { get; init; }

    public StoryTranslation Translation { get; init; }

    /// <summary>What of the shown translation is still in English; 0 is the title.</summary>
    public IReadOnlyList<int> Untranslated { get; init; } = [];

    /// <summary>The text blocks of the sample that are in English.</summary>
    public IReadOnlyList<int> SampleOriginal { get; init; } = [];
}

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
    public StoryTranslation Translation { get; init; }
}

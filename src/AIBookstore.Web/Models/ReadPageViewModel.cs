using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

/// <summary>One page of a story, as read at /stories/{id}/pages/{n}.</summary>
public sealed record ReadPageViewModel(
    string Id,
    string Title,
    string AgeGroup,
    bool IsDraft,
    StoryPage Page,
    int PageCount)
{
    public StoryTranslation Translation { get; init; }

    /// <summary>What of the shown translation is still in English; 0 is the title.</summary>
    public IReadOnlyList<int> Untranslated { get; init; } = [];

    public string PageUrl(int number) => $"{StoryLibraryViewModel.ProductUrl(Id)}/pages/{number}";
}

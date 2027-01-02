using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

/// <summary>One story in the list, with the title as a reader sees it.</summary>
public sealed record StoryCard(string Id, string Title, string AgeGroup)
{
    public StoryTranslation Translation { get; init; }

    /// <summary>The translation left the title in English.</summary>
    public bool TitleIsEnglish { get; init; }
}

/// <param name="Stories">The stories of the current page.</param>
/// <param name="Query">The search text, echoed into this one response only.</param>
public sealed record StoryLibraryViewModel(string? AgeGroup, IReadOnlyList<StoryCard> Stories)
{
    public const int PageSize = 24;

    // The age bands of the story library folders. Labels are the Catalog resources "Age_<value>".
    public static IReadOnlyList<string> AgeGroups { get; } = ["preschool", "class1-4", "age11-14", "age15-18"];

    public string? Tag { get; init; }

    public string Query { get; init; } = string.Empty;

    public int Total { get; init; }

    public int Page { get; init; } = 1;

    public int PageCount => Math.Max(1, (Total + PageSize - 1) / PageSize);

    // Closed filters and the page number only: the search text never goes into a URL.
    public string PageUrl(int page)
    {
        var query = new List<string>();
        if (AgeGroup is not null) query.Add("ageGroup=" + Uri.EscapeDataString(AgeGroup));
        if (Tag is not null) query.Add("tag=" + Uri.EscapeDataString(Tag));
        query.Add("page=" + page);
        return "/stories?" + string.Join('&', query);
    }

    public static string ProductUrl(string id) =>
        "/stories/" + string.Join('/', id.Split('/').Select(Uri.EscapeDataString));
}

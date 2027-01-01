using AIBookstore.Application.Books;

namespace AIBookstore.Application.Stories;

/// <summary>
/// The story illustrations a book needs (order design section 3.1): one for the title page, one for
/// every picture page, and text pages by age. Dedication, imprint and cover back have none.
/// </summary>
public static class PictureCount
{
    public static int For(BookPlan plan, string ageGroup) =>
        Mark(plan.Pages, ageGroup).Count(page => page.HasPicture);

    // The one place that decides which pages are illustrated; the planner stores the answer.
    internal static List<BookPage> Mark(IReadOnlyList<BookPage> pages, string ageGroup)
    {
        var textPage = 0;
        return pages
            .Select(page => page with
            {
                HasPicture = page.Kind switch
                {
                    BookPageKind.Title or BookPageKind.Picture => true,
                    BookPageKind.Text => IsIllustrated(ageGroup, textPage++, page.StartsScene),
                    _ => false
                }
            })
            .ToList();
    }

    private static bool IsIllustrated(string ageGroup, int textPage, bool startsScene) => ageGroup switch
    {
        "preschool" or "class1-4" => true,
        "age11-14" => textPage % 2 == 0,
        "age15-18" => textPage == 0 || startsScene,
        _ => throw new ArgumentException("Unknown age group.", nameof(ageGroup))
    };
}

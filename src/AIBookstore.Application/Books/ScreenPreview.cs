using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Books;

/// <summary>
/// The short page-turn preview of a story that is too short to print. It is for the screen only:
/// print and order sizes come from <see cref="BookSizes"/> and <see cref="BookPlanner.Plan"/> alone.
/// </summary>
public static class ScreenPreview
{
    // Not a print size: title, dedication, imprint and 13 pages of story and pictures.
    private const int Sheets = 16;

    // At least this many text pages, of this many words on average.
    private const int MinTextPages = 5;
    private const int MinPageWords = 8;

    /// <summary>
    /// The preview of a story too short for every print size. Null when the story can be printed,
    /// is too long, or is too short even for the screen.
    /// </summary>
    public static BookPlan? For(
        IReadOnlyList<string> paragraphs, string ageGroup, string language,
        IReadOnlyCollection<int>? original = null)
    {
        var print = BookPlanner.Plan(paragraphs, ageGroup, language, BookSizes.Allowed(ageGroup)[0], original);
        if (print.Rejection != BookRejection.TooShort || BookSizes.Automatic(paragraphs, ageGroup, language) is not null)
        {
            return null;
        }

        var natural = PageSplitter.Split(paragraphs, BookPlanner.WordLimit(ageGroup, language), original);
        var words = natural.Sum(p => PageSplitter.CountWords(p.Text));
        var slots = Sheets - BookSizes.FixedPages;
        if (natural.Count > slots || words < BookPlanner.MinStoryWords)
        {
            return null;
        }

        var text = TextPages(natural, words, slots);
        return text is null
            ? null
            : new BookPlan(PictureCount.Mark(BookPlanner.Layout(text, slots), ageGroup), null);
    }

    // A short story is divided over fewer text pages and gets more pictures.
    private static IReadOnlyList<StoryPage>? TextPages(IReadOnlyList<StoryPage> natural, int words, int slots)
    {
        var wanted = slots - slots / 3;
        if (natural.Count >= wanted)
        {
            return natural;
        }

        for (var target = Math.Min(wanted, words / MinPageWords); target >= MinTextPages; target--)
        {
            if (target <= natural.Count)
            {
                return natural;
            }

            if (BookPlanner.Spread(natural, target) is { } spread)
            {
                return spread;
            }
        }

        return null;
    }
}

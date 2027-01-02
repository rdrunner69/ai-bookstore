namespace AIBookstore.Application.Books;

/// <summary>Two facing pages; one side is empty at either end of the book.</summary>
public sealed record BookSpread(BookSheet? Left, BookSheet? Right);

public static class Spreads
{
    /// <summary>Page 1 alone on the right, then 2|3, 4|5 and so on.</summary>
    public static IReadOnlyList<BookSpread> Of(IReadOnlyList<BookSheet> pages)
    {
        if (pages.Count == 0)
        {
            return [];
        }

        var spreads = new List<BookSpread> { new(null, pages[0]) };
        for (var left = 1; left < pages.Count; left += 2)
        {
            spreads.Add(new BookSpread(pages[left], left + 1 < pages.Count ? pages[left + 1] : null));
        }

        return spreads;
    }
}

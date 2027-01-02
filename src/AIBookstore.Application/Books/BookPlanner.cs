using System.Text.RegularExpressions;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Books;

/// <summary>
/// Plans a book of exactly 16, 32 or 64 interior pages (design section 7). Text is never cut.
/// Pass the story as written, with its tokens and never personalised: art notes are taken from it.
/// </summary>
public static class BookPlanner
{
    private const int MinStoryWords = 40;

    // A 16 page book of a short story: at least this many text pages, of this many words on average.
    private const int MinShortTextPages = 5;
    private const int ShortPageWords = 8;

    // No half of a divided page is smaller than this.
    private const int MinPartWords = 4;

    // original names, from 1, the paragraphs left in the original language. It does not change the layout.
    public static BookPlan Plan(
        IReadOnlyList<string> paragraphs, string ageGroup, string language, int pageCount,
        IReadOnlyCollection<int>? original = null)
    {
        if (pageCount is not (16 or 32 or 64))
        {
            throw new ArgumentOutOfRangeException(nameof(pageCount), "A book has 16, 32 or 64 pages.");
        }

        var limit = WordLimit(ageGroup, language);
        var natural = PageSplitter.Split(paragraphs, limit, original);
        var words = natural.Sum(p => PageSplitter.CountWords(p.Text));
        var slots = pageCount - BookSizes.FixedPages;

        if (!BookSizes.Allowed(ageGroup).Contains(pageCount))
        {
            var largest = BookSizes.Allowed(ageGroup)[^1] - BookSizes.FixedPages;
            return Reject(natural.Count > largest ? BookRejection.TooLong : BookRejection.TooShort);
        }

        if (natural.Count > slots)
        {
            return Reject(BookRejection.TooLong);
        }

        if (words < MinStoryWords)
        {
            return Reject(BookRejection.TooShort);
        }

        var text = TextPages(natural, words, limit, slots);
        return text is null ? Reject(BookRejection.TooShort) : new BookPlan(PictureCount.Mark(Layout(text, slots), ageGroup), null);
    }

    // German words are longer, so a German page holds 15% fewer of them.
    internal static int WordLimit(string ageGroup, string language)
    {
        var english = PageSplitter.WordLimit(ageGroup);
        return language switch
        {
            "en" => english,
            "de" => english * 85 / 100,
            _ => throw new ArgumentException("Unknown language.", nameof(language))
        };
    }

    private static BookPlan Reject(BookRejection reason) => new([], reason);

    // Art pages fill at most a third of a book. A story with fewer text pages is spread thinner.
    private static IReadOnlyList<StoryPage>? TextPages(
        IReadOnlyList<StoryPage> natural, int words, int limit, int slots)
    {
        var wanted = slots - slots / 3;
        if (natural.Count >= wanted)
        {
            return natural;
        }

        if (slots + BookSizes.FixedPages > 16)
        {
            // A larger book is only for a story that still half fills its text pages.
            return words * 2 >= wanted * limit ? Spread(natural, wanted) : null;
        }

        // A short story gets a 16 page book with more pictures.
        for (var target = Math.Min(wanted, words / ShortPageWords); target >= MinShortTextPages; target--)
        {
            if (target <= natural.Count)
            {
                return natural;
            }

            if (Spread(natural, target) is { } spread)
            {
                return spread;
            }
        }

        return null;
    }

    // Divides the fullest page until there are enough. Null when no page can be divided further.
    private static IReadOnlyList<StoryPage>? Spread(IReadOnlyList<StoryPage> natural, int target)
    {
        var pages = natural.ToList();
        while (pages.Count < target)
        {
            var divided = false;
            foreach (var page in pages.OrderByDescending(p => PageSplitter.CountWords(p.Text)))
            {
                if (Divide(page) is not var (first, second))
                {
                    continue;
                }

                var index = pages.IndexOf(page);
                pages[index] = first;
                pages.Insert(index + 1, second);
                divided = true;
                break;
            }

            if (!divided)
            {
                return null;
            }
        }

        return pages;
    }

    // Cuts near the middle: at a sentence end if there is one, else after a comma, else between words.
    private static (StoryPage, StoryPage)? Divide(StoryPage page)
    {
        // A {a|b|c} token is one word here, so it is never torn apart.
        var words = Regex.Matches(page.Text, @"(?:\{[^{}]*\}|[^\s{}]|[{}])+").ToList();
        if (words.Count < MinPartWords * 2)
        {
            return null;
        }

        var cut = Enumerable.Range(MinPartWords, words.Count - MinPartWords * 2 + 1)
            .MinBy(c => (Rank(words[c - 1].Value, c, words.Count), Math.Abs(c * 2 - words.Count)));

        var head = page.Text[..words[cut].Index].TrimEnd();
        var tail = page.Text[words[cut].Index..];

        // A note the author wrote stays with the first part; other notes follow their own text.
        var authored = page.ArtNote != ArtNote.Extract(page.Text).ArtNote;

        // A cut inside a paragraph leaves a part of it on both pages.
        var headBlocks = Blocks(head);
        var tailStart = page.Text[head.Length..words[cut].Index].Contains("\n\n") ? headBlocks : headBlocks - 1;
        return (
            page with
            {
                Text = head,
                ArtNote = authored ? page.ArtNote : ArtNote.Extract(head).ArtNote,
                OriginalBlocks = page.OriginalBlocks.Where(b => b < headBlocks).ToArray()
            },
            page with
            {
                Text = tail,
                ArtNote = ArtNote.Extract(tail).ArtNote,
                StartsScene = false,
                OriginalBlocks = page.OriginalBlocks.Where(b => b >= tailStart).Select(b => b - tailStart).ToArray()
            });
    }

    private static int Blocks(string text) => text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Length;

    private static int Rank(string wordBefore, int cut, int count)
    {
        // A cut far from the middle would leave a nearly empty page.
        if (cut * 3 < count || cut * 3 > count * 2)
        {
            return 2;
        }

        if (Regex.IsMatch(wordBefore, @"[.!?][""'\u201C\u201D\u2019\u00BB]*$"))
        {
            return 0;
        }

        return Regex.IsMatch(wordBefore, @"[,;:]$") ? 1 : 2;
    }

    // Text pages are spaced evenly over the free pages; each gap shows the scene just read.
    private static List<BookPage> Layout(IReadOnlyList<StoryPage> text, int slots)
    {
        var pages = new List<BookPage>
        {
            new(BookPageKind.Title, string.Empty, "Title picture for the story."),
            new(BookPageKind.Dedication, string.Empty, "Small ornament for the dedication.")
        };

        var next = 0;
        for (var slot = 0; slot < slots; slot++)
        {
            if (next < text.Count && slot == next * slots / text.Count)
            {
                pages.Add(new BookPage(BookPageKind.Text, text[next].Text, text[next].ArtNote)
                {
                    StartsScene = text[next].StartsScene,
                    OriginalBlocks = text[next].OriginalBlocks
                });
                next++;
            }
            else
            {
                pages.Add(new BookPage(BookPageKind.Picture, string.Empty, text[next - 1].ArtNote));
            }
        }

        pages.Add(new BookPage(BookPageKind.End, string.Empty, "Closing picture for the story."));
        return pages;
    }
}

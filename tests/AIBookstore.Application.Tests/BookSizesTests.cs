using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>
/// #53: a book has exactly 16, 32 or 64 interior pages. Title, dedication and end page leave
/// 13, 29 or 61 pages for story text and pictures.
/// </summary>
public class BookSizesTests
{
    // 131 words: twelve sentences of ten words and one of eleven.
    private static string[] ShortStory() =>
        Enumerable.Range(1, 13)
            .Select(s => string.Join(' ', Enumerable.Range(1, s == 13 ? 11 : 10).Select(w => $"s{s}w{w}")) + ".")
            .ToArray();

    // T1: print books are hardcover with at least 32 pages, so no story is offered 16.
    [Theory]
    [InlineData("preschool")]
    [InlineData("class1-4")]
    [InlineData("age11-14")]
    [InlineData("age15-18")]
    public void Fitting_StoryOf131Words_OffersNoSizeUnder32(string ageGroup)
    {
        var story = ShortStory();
        Assert.Equal(131, BookSizes.WordCount(story));

        var byText = BookSizes.Fitting(story, ageGroup, "en");
        var byPages = BookSizes.Fitting(PageSplitter.Split(story, ageGroup).Count, ageGroup);

        Assert.DoesNotContain(16, byText);
        Assert.DoesNotContain(16, byPages);
    }
    // T2: the largest book that still fits. Guards against an off-by-one in the fixed pages.
    [Theory]
    [InlineData("preschool", 13, 32)]
    [InlineData("preschool", 29, 32)]
    [InlineData("class1-4", 13, 32)]
    [InlineData("class1-4", 29, 32)]
    [InlineData("class1-4", 61, 64)]
    public void Fitting_TextPagesFillEveryFreePage_OffersThatSize(string ageGroup, int textPages, int size)
    {
        var sizes = BookSizes.Fitting(textPages, ageGroup);

        Assert.Contains(size, sizes);
        Assert.All(sizes, n => Assert.True(textPages <= n - 3, $"{textPages} text pages do not fit {n}."));
    }

    // T3: too long is rejected, never cut to fit.
    [Theory]
    [InlineData("preschool", 30)]
    [InlineData("class1-4", 62)]
    [InlineData("age11-14", 62)]
    [InlineData("age15-18", 62)]
    public void Fitting_MoreTextPagesThanTheLargestBookHolds_OffersNoSize(string ageGroup, int textPages)
    {
        var sizes = BookSizes.Fitting(textPages, ageGroup);

        Assert.Empty(sizes);
    }

    // #60: the most text pages any book for the age group holds.
    [Theory]
    [InlineData("preschool", 29)]
    [InlineData("class1-4", 61)]
    [InlineData("age15-18", 61)]
    public void MaxTextPages_IsTheLargestBookWithoutItsFixedPages(string ageGroup, int expected)
    {
        Assert.Equal(expected, BookSizes.MaxTextPages(ageGroup));
    }
}

using System.Collections;
using AIBookstore.Application.Books;

namespace AIBookstore.Application.Tests;

/// <summary>#68 book-preview design, slice S1, tests 9 and 10.</summary>
public sealed class BookSpreadsAndCoverArtTests
{
    // T9
    [Fact]
    public void Of_SixteenPages_ReturnsNineSpreadsWithSinglesAtBothEnds()
    {
        var sheetType = BookSeam.Type("BookSheet");
        var pages = Array.CreateInstance(sheetType, 16);
        for (var number = 1; number <= 16; number++)
        {
            pages.SetValue(
                BookSeam.New("BookSheet", number, BookPageKind.Text, new[] { "text" }, null), number - 1);
        }

        var spreads = ((IEnumerable)BookSeam.CallStatic("Spreads", "Of", pages)!).Cast<object>().ToList();

        int? Number(object spread, string side) =>
            BookSeam.Get(spread, side) is { } sheet ? (int)BookSeam.Get(sheet, "Number")! : null;

        var actual = spreads.Select(s => (Number(s, "Left"), Number(s, "Right")));
        var expected = new (int?, int?)[]
        {
            (null, 1), (2, 3), (4, 5), (6, 7), (8, 9), (10, 11), (12, 13), (14, 15), (16, null)
        };
        Assert.Equal(expected, actual);
    }

    // T10: golden values taken from Web/Models/CoverArt before the move.
    [Theory]
    [InlineData("", 5, 2, "5,2 6,5 1,4 4,7 4,1")]
    [InlineData("preschool/the-little-lantern", 4, 6, "4,6 5,9 0,8 3,1 3,5")]
    [InlineData("class1-4/fox", 1, 7, "1,7 2,0 5,9 0,2 0,6")]
    public void ForPage_MovedCoverArt_GivesSamePaletteAndMotifAsBefore(
        string storyId, int palette, int motif, string pages)
    {
        var type = BookSeam.Type("CoverArt");

        var cover = BookSeam.CallStatic("CoverArt", "For", storyId)!;

        string Pair(object art) => $"{BookSeam.Get(art, "Palette")},{BookSeam.Get(art, "Motif")}";
        Assert.Equal($"{palette},{motif}", Pair(cover));
        var actual = new[] { 1, 2, 5, 16, 64 }
            .Select(n => Pair(BookSeam.Call(type, cover, "ForPage", n)!));
        Assert.Equal(pages, string.Join(' ', actual));
    }
}

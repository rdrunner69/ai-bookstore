namespace AIBookstore.Web.Tests;

/// <summary>#80: the book preview names where the story came from.</summary>
public class BookSourceLineTests
{
    // T9: the header lines follow the title, where the file format takes them.
    [Theory]
    [InlineData(true, "en", "Brothers Grimm", "Source: Brothers Grimm")]
    [InlineData(false, "de", "Brothers Grimm", "Quelle: Brothers Grimm")]
    [InlineData(true, "en", null, "Source: AI Bookstore")]
    [InlineData(false, "de", null, "Quelle: AI Bookstore")]
    public async Task Book_Preview_EndSheetNamesTheSource(bool english, string language, string? source, string expected)
    {
        using var site = new StoreTestSite();
        var header = $"\nLANGUAGE: {language}" + (source is null ? string.Empty : $"\nSOURCE: {source}");
        var id = site.Add("preschool", "fox", "The Fox" + header, body: StoreTestSite.Body(3, 20));

        var document = await site.Open(english: english).Page($"/stories/{id}/book");

        var end = document.QuerySelectorAll("ol.book > li.sheet").Last();
        Assert.Contains(expected, end.QuerySelectorAll("p").Select(p => p.TextContent.Trim()));
    }
}

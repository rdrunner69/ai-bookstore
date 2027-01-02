using AngleSharp.Html.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>#61 review: the book views mark English like the reading pages do, and titles say their language.</summary>
public class PartialBookTests
{
    // 30 words each; 14 paragraphs make both stories long enough for a 32 page book.
    private static readonly string German = string.Join(' ', Enumerable.Repeat("Wort", 29)) + " Ende.";
    private static readonly string English = string.Join(' ', Enumerable.Repeat("word", 29)) + " end.";

    private static string Add(StoreTestSite site, string extra = "PARTIAL: 2\n", string title = "Der Fuchs")
    {
        var id = site.Add("preschool", "fox", "The Fox", body: string.Join("\n\n", Enumerable.Repeat(English, 14)) + "\n");
        var second = extra.Contains('2') ? English : German;
        site.AddVariant(id, title, string.Join("\n\n", new[] { German, second }.Concat(Enumerable.Repeat(German, 12))) + "\n", extra);
        return id;
    }

    private static string BookText(IHtmlDocument page) => string.Join(
        ' ', page.QuerySelectorAll("ol.book .words p").Select(p => p.TextContent.Trim()));

    private static void AssertMarked(IHtmlDocument page)
    {
        Assert.NotEmpty(page.ById("translation-partial").Text());
        var marked = page.QuerySelectorAll("ol.book .words p[lang='en']");
        Assert.NotEmpty(marked);
        Assert.All(marked, p => Assert.DoesNotContain("Wort", p.TextContent));
        var others = page.QuerySelectorAll("ol.book .words p:not([lang])");
        Assert.All(others, p => Assert.DoesNotContain("word", p.TextContent));
        Assert.Contains("Wort", BookText(page));
        Assert.Equal(30, BookText(page).Split(' ').Count(w => w is "word" or "end."));
    }

    [Fact]
    public async Task BookPage_PartialStory_MarksTheEnglishParagraphs()
    {
        using var site = new StoreTestSite();
        var id = Add(site);
        var host = site.Open();

        AssertMarked(await host.Page($"/stories/{id}/book"));
    }

    [Fact]
    public async Task PersonaliseBook_PartialStory_MarksTheEnglishParagraphs()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "play", "{name} Plays", body: string.Join("\n\n", new[] { English, $"{{name}}'s {English}" }.Concat(Enumerable.Repeat(English, 12))) + "\n");
        site.AddTemplateVariant(id, "{name} spielt\nPARTIAL: 2",
            string.Join("\n\n", new[] { German, $"{{name}}'s {English}" }.Concat(Enumerable.Repeat(German, 12))) + "\n");
        var host = site.Open();

        var form = (await host.Page("/personalise")).ById("personalise-form");
        var fields = StorePages.FormFields(form);
        fields["childName"] = "Mia";
        fields["storyId"] = id;
        var book = await StorePages.ReadPage(
            await host.Client.PostAsync("/personalise/book", new FormUrlEncodedContent(fields)));

        AssertMarked(book);
        Assert.Contains("Mia's", BookText(book));
    }

    [Fact]
    public async Task BookPage_FullyTranslatedStory_HasNoMarks()
    {
        using var site = new StoreTestSite();
        var id = Add(site, "");
        var host = site.Open();

        var page = await host.Page($"/stories/{id}/book");

        Assert.Empty(page.AllById("translation-partial"));
        Assert.Empty(page.QuerySelectorAll("ol.book [lang='en'], h1[lang]"));
    }

    [Fact]
    public async Task EnglishTitle_IsMarkedWhereverItIsShown()
    {
        using var site = new StoreTestSite();
        var id = Add(site, "PARTIAL: 0\n", "The Fox");
        var host = site.Open();

        var list = await host.Page("/stories");
        var product = await host.Page($"/stories/{id}");
        var read = await host.Page($"/stories/{id}/pages/1");
        var book = await host.Page($"/stories/{id}/book");

        Assert.Equal("en", list.ById("story-title").GetAttribute("lang"));
        Assert.Equal("en", product.QuerySelector("[aria-current='page']")!.GetAttribute("lang"));
        Assert.Equal("en", read.ById("read-back").GetAttribute("lang"));
        Assert.Equal("en", book.QuerySelector("h1.book-heading")!.GetAttribute("lang"));
        Assert.Equal("en", book.QuerySelector("ol.book h2")!.GetAttribute("lang"));
        Assert.All([list, product, read, book], page =>
            Assert.Equal(page == list ? null : "en", page.QuerySelector("title")!.GetAttribute("lang")));
    }

    [Fact]
    public async Task Notice_OnlyTheTitleInEnglish_SpeaksOfTheTitle()
    {
        using var site = new StoreTestSite();
        var id = Add(site, "PARTIAL: 0\n", "The Fox");
        var host = site.Open();

        var notice = (await host.Page($"/stories/{id}")).ById("translation-partial").Text();

        Assert.Contains("Titel", notice);
        Assert.DoesNotContain("markiert", notice);
    }
}

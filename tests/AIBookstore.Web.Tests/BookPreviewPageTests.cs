using System.Net;
using System.Text.RegularExpressions;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Books;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>
/// #68 S3: GET /stories/{id}/book shows a library story as a static book.
/// Contract: "ol.book > li.sheet" with data-side, one "p" per paragraph, drawings as aria-hidden svg.
/// Test ids: book-back, book-unavailable, book-read-link, product-book-link.
/// </summary>
public class BookPreviewPageTests
{
    private static IElement[] Sheets(IHtmlDocument document) =>
        document.QuerySelectorAll("ol.book > li.sheet").ToArray();

    private static string Squash(string text) => Regex.Replace(text, @"\s+", " ").Trim();

    private static string[] Paragraphs(IElement sheet) =>
        sheet.QuerySelectorAll("p").Select(p => Squash(p.TextContent)).ToArray();

    // Distinct words in every paragraph, so a page in the wrong place is noticed.
    private static string Numbered(int paragraphs, int words) =>
        string.Join("\n\n", Enumerable.Range(1, paragraphs).Select(i =>
            string.Join(' ', Enumerable.Repeat($"p{i}", words - 1)) + " end.")) + "\n";

    private static IReadOnlyList<BookPage> Plan(string body, string title, string age)
    {
        var paragraphs = StoryCleaner.Clean(body, title).Paragraphs;
        var size = BookSizes.Automatic(paragraphs, age, "en");
        Assert.NotNull(size);
        return BookPlanner.Plan(paragraphs, age, "en", size!.Value).Pages;
    }

    // A template long enough for a book; its first paragraph carries the name.
    private static string TemplateBody => "{name} went out to play.\n\n" + StoreTestSite.Body(14, 35);

    // T15
    [Theory]
    [InlineData("preschool", 16, 30)]
    [InlineData("class1-4", 24, 60)]
    public async Task Book_ListedStory_RendersAllSheetsInOrderWithSides(string age, int paragraphs, int words)
    {
        using var site = new StoreTestSite();
        var body = "[art: SECRET-ART-NOTE]\n\n" + Numbered(paragraphs, words);
        var id = site.Add(age, "fox", "The Fox", body: body);
        var host = site.Open(english: true);
        var plan = Plan(body, "The Fox", age);

        var document = await host.Page($"/stories/{id}/book");

        var sheets = Sheets(document);
        Assert.Equal(plan.Count, sheets.Length);
        Assert.Equal(
            Enumerable.Range(1, plan.Count).Select(n => n % 2 == 1 ? "right" : "left"),
            sheets.Select(s => s.GetAttribute("data-side")));
        Assert.Contains("The Fox", sheets[0].TextContent);
        for (var i = 0; i < plan.Count; i++)
        {
            if (plan[i].Kind == BookPageKind.Text)
            {
                Assert.Equal(
                    plan[i].Text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(Squash),
                    Paragraphs(sheets[i]));
            }

            var drawings = sheets[i].QuerySelectorAll("svg");
            Assert.Equal(plan[i].HasPicture, drawings.Length > 0);
            Assert.All(drawings, svg => Assert.Equal("true", svg.GetAttribute("aria-hidden")));
        }

        Assert.DoesNotContain("SECRET-ART-NOTE", document.DocumentElement.OuterHtml);
    }

    // S2 gap
    [Fact]
    public async Task Book_MachineTranslation_EndSheetShowsTheImprintOfTheBookLanguage()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox", body: StoreTestSite.Body(14, 35));
        site.AddVariant(id, "Der Fuchs",
            "Der Fuchs lief.\n\n" + StoreTestSite.Body(7, 30) + "\n[page]\n\nDer Fuchs schlief.\n\n" + StoreTestSite.Body(7, 30));
        var host = site.Open();

        var sheets = Sheets(await host.Page($"/stories/{id}/book"));

        Assert.NotEmpty(sheets);
        Assert.Contains("Der Fuchs", sheets[0].TextContent);
        Assert.Equal(
            LibraryImprint("de", StoryTranslation.Machine),
            Paragraphs(sheets[^1]));
    }

    // S2 gap: German site, English story without a translation.
    [Fact]
    public async Task Book_UntranslatedStoryOnGermanSite_ImprintIsEnglish()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "owl", "The Owl");
        var host = site.Open();

        var sheets = Sheets(await host.Page($"/stories/{id}/book"));

        Assert.NotEmpty(sheets);
        Assert.Equal(
            LibraryImprint("en", StoryTranslation.Original),
            Paragraphs(sheets[^1]));
    }

    // T6: too short to print keeps the short page-turn preview, on screen only.
    [Theory]
    [InlineData("preschool", 6, 30)]
    [InlineData("class1-4", 12, 60)]
    public async Task Book_StoryTooShortFor32Pages_ShowsScreenOnlyPreview(string age, int paragraphs, int words)
    {
        using var site = new StoreTestSite();
        var id = site.Add(age, "short", "Short", body: StoreTestSite.Body(paragraphs, words));
        var host = site.Open(english: true);

        var document = await host.Page($"/stories/{id}/book");

        Assert.Equal(16, Sheets(document).Length);
        Assert.Contains("too short for a printed book", document.ById("book-screen-only").Text());
    }

    // Guard: the note belongs to short stories only.
    [Fact]
    public async Task Book_PrintableStory_HasNoScreenOnlyNote()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox");
        var host = site.Open(english: true);

        var document = await host.Page($"/stories/{id}/book");

        Assert.NotEmpty(Sheets(document));
        Assert.Empty(document.AllById("book-screen-only"));
    }

    // The test library tags its files public-domain and names no source, like the real one.
    private static IReadOnlyList<string> LibraryImprint(string language, StoryTranslation translation) =>
        new ResxBookTextSource().For(language, string.Empty, translation, string.Empty, isPublicDomain: true).Imprint;

    // T16
    [Theory]
    [InlineData("/stories/preschool/nothing/book")]
    [InlineData("/stories/preschool/fox/book/book")]
    [InlineData("/stories/preschool/fox/pages/1/book")]
    [InlineData("/stories/preschool%2F..%2Fpreschool%2Ffox/book")]
    public async Task Book_UnknownOrUnlistedId_ReturnsNotFound(string url)
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox");
        var host = site.Open();
        Assert.NotEmpty(Sheets(await host.Page($"/stories/{id}/book")));

        var document = await host.Page(url, HttpStatusCode.NotFound);

        Assert.Empty(Sheets(document));
    }

    // T16: "book" is also a possible story name.
    [Fact]
    public async Task Book_StoryNamedBook_KeepsItsProductPageAndHasAPreview()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "book", "The Book");
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");
        var preview = await host.Page($"/stories/{id}/book");

        Assert.Empty(Sheets(product));
        Assert.Equal("The Book", product.ById("product-title").Text());
        Assert.NotEmpty(Sheets(preview));
    }

    // T17
    [Fact]
    public async Task Book_DraftOutsideDevelopment_ReturnsNotFound()
    {
        using var development = new StoreTestSite { TemplateFolder = "templates-draft" };
        var draft = development.AddTemplate("preschool", "play", "{name} Plays", body: TemplateBody);
        var allowed = await development.Open().Page($"/stories/{draft}/book");
        Assert.NotEmpty(Sheets(allowed));

        using var production = new StoreTestSite { TemplateFolder = "templates-draft" };
        var hidden = production.AddTemplate("preschool", "play", "{name} Plays", body: TemplateBody);
        var published = production.Add("preschool", "fox", "The Fox");
        var host = production.Open(environment: "Production");

        Assert.NotEmpty(Sheets(await host.Page($"/stories/{published}/book")));
        Assert.Empty(Sheets(await host.Page($"/stories/{hidden}/book", HttpStatusCode.NotFound)));
    }

    // Section 4.1: the GET preview never takes a name from the address.
    [Fact]
    public async Task Book_TemplateWithNameInQuery_ShowsOnlyTheSampleName()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "play", "{name} Plays", body: TemplateBody);
        var host = site.Open();

        var document = await host.Page($"/stories/{id}/book?childName=Zelda&name=Zelda");

        Assert.Contains(Sheets(document), s => Paragraphs(s).Contains("Kim went out to play."));
        Assert.DoesNotContain("{name}", document.DocumentElement.OuterHtml);
        Assert.DoesNotContain("Zelda", document.DocumentElement.OuterHtml);
    }

    // T18
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Book_NoFittingSize_ShowsTranslatedMessageAndNoSheets(bool english)
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "long", "Long", body: StoreTestSite.Body(200, 100));
        var host = site.Open(english);

        var document = await host.Page($"/stories/{id}/book");

        Assert.Empty(Sheets(document));
        var message = document.ById("book-unavailable").Text();
        Assert.NotEmpty(message);
        Assert.Equal($"/stories/{id}/pages/1", document.ById("book-read-link").GetAttribute("href"));

        host.Client.DefaultRequestHeaders.Remove("Cookie");
        if (!english) host.Client.UseEnglish();
        var other = await host.Page($"/stories/{id}/book");
        Assert.NotEqual(message, other.ById("book-unavailable").Text());
    }

    // T19
    [Fact]
    public async Task Book_StoryTextWithMarkup_IsEncoded()
    {
        const string text = "<script>alert('x')</script> & <img src=x onerror=alert(1)>";
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The <b>Fox</b>", body: text + "\n\n" + StoreTestSite.Body(14, 35));
        var host = site.Open(english: true);

        var document = await host.Page($"/stories/{id}/book");

        var sheets = Sheets(document);
        Assert.Contains(sheets, s => Paragraphs(s).Contains(text));
        Assert.Contains("The <b>Fox</b>", sheets[0].TextContent);
        Assert.Empty(document.QuerySelectorAll("ol.book script, ol.book img, ol.book b, [onerror]"));
    }

    // T20
    [Fact]
    public async Task Book_GermanAndEnglishUi_LabelsAreTranslated()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox");
        var host = site.Open();

        var germanPage = await host.Page($"/stories/{id}/book");
        var german = germanPage.ById("book-back");
        host.Client.UseEnglish();
        var englishPage = await host.Page($"/stories/{id}/book");
        var english = englishPage.ById("book-back");
        Assert.NotEmpty(Sheets(germanPage));
        Assert.NotEmpty(Sheets(englishPage));

        Assert.Equal($"/stories/{id}", german.GetAttribute("href"));
        Assert.Equal($"/stories/{id}", english.GetAttribute("href"));
        Assert.NotEmpty(german.Text());
        Assert.NotEmpty(english.Text());
        Assert.NotEqual(german.Text(), english.Text());
    }

    // T21
    [Fact]
    public async Task Book_Response_ReferencesOnlyLocalAssetsAndNoInlineScript()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}/book");

        Assert.NotEmpty(Sheets(document));
        var styles = document.QuerySelectorAll("link[href]").Select(e => e.GetAttribute("href")!).ToArray();
        var scripts = document.QuerySelectorAll("script").ToArray();
        Assert.Contains(styles, href => href.StartsWith("/css/book.css", StringComparison.Ordinal));
        Assert.Contains(scripts, s => s.GetAttribute("src")?.StartsWith("/js/book.js", StringComparison.Ordinal) == true);
        Assert.All(scripts, s =>
        {
            Assert.NotNull(s.GetAttribute("src"));
            Assert.Empty(s.TextContent.Trim());
        });
        var urls = styles.Concat(document.QuerySelectorAll("[src]").Select(e => e.GetAttribute("src")!));
        Assert.All(urls, url => Assert.Matches("^(/(?!/)|data:)", url));
        Assert.DoesNotContain(
            document.All.SelectMany(e => e.Attributes),
            a => a.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase));
    }

    // T22
    [Theory]
    [InlineData("/css/book.css", "text/css", "Development")]
    [InlineData("/js/book.js", "text/javascript", "Development")]
    [InlineData("/css/book.css", "text/css", "Production")]
    [InlineData("/js/book.js", "text/javascript", "Production")]
    public async Task StaticFiles_BookCssAndScript_AreServed(string url, string contentType, string environment)
    {
        using var site = new StoreTestSite();
        var host = site.Open(environment: environment);

        var response = await host.Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty((await response.Content.ReadAsStringAsync()).Trim());
    }

    // S3: "See as book" on the product page.
    [Fact]
    public async Task Product_ListedStory_LinksToTheBookPreviewInBothLanguages()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox");
        var host = site.Open();

        var german = (await host.Page($"/stories/{id}")).ById("product-book-link");
        host.Client.UseEnglish();
        var english = (await host.Page($"/stories/{id}")).ById("product-book-link");

        Assert.Equal($"/stories/{id}/book", german.GetAttribute("href"));
        Assert.NotEmpty(german.Text());
        Assert.NotEqual(german.Text(), english.Text());
    }
}

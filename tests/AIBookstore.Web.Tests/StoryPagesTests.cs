using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>
/// #59: a story is read page by page at /stories/{id}/pages/{n}, and both the page size and the
/// font size follow the age group.
/// </summary>
public class StoryPagesTests
{
    // Three preschool pages: two forced breaks.
    private const string ThreePages =
        "The fox woke up.\n\n[page]\n\n[art: a red fox by a pond]\n\nThe fox ran home.\n\n[page]\n\nThe fox slept.\n";

    private static string AddThree(StoreTestSite site) => site.Add("preschool", "fox", "The Fox", body: ThreePages);

    private static double Size(IElement element)
    {
        var match = Regex.Match(element.GetAttribute("style") ?? "", @"--story-size:\s*([\d.]+)rem");
        Assert.True(match.Success, "No story font size on the element.");
        return double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static async Task<IElement> Preview(WebTestHost host, string id)
    {
        var form = (await host.Page("/personalise")).ById("personalise-form");
        var fields = StorePages.FormFields(form);
        fields["childName"] = "Mia";
        fields["storyId"] = id;
        var response = await host.Client.PostAsync("/personalise", new FormUrlEncodedContent(fields));
        return (await StorePages.ReadPage(response)).QuerySelector("[data-testid='preview-page']")!;
    }

    [Fact]
    public async Task ReadPage_MiddlePage_ShowsItsTextPositionAndNeighbours()
    {
        using var site = new StoreTestSite();
        var id = AddThree(site);
        var host = site.Open(english: true);

        var document = await host.Page($"/stories/{id}/pages/2");

        Assert.Equal("The Fox", document.ById("read-title").Text());
        Assert.Equal("The fox ran home.", document.ById("read-page-text").Text());
        Assert.Equal("Page 2 of 3", document.ById("read-page-number").Text());
        Assert.Equal($"/stories/{id}/pages/1", document.ById("read-prev").GetAttribute("href"));
        Assert.Equal($"/stories/{id}/pages/3", document.ById("read-next").GetAttribute("href"));
        Assert.Equal($"/stories/{id}", document.ById("read-back").GetAttribute("href"));
        Assert.DoesNotContain("[art", document.DocumentElement.TextContent);
        Assert.DoesNotContain("[page", document.DocumentElement.TextContent);
    }

    [Fact]
    public async Task ReadPage_FirstAndLastPage_HaveOnlyOneNeighbour()
    {
        using var site = new StoreTestSite();
        var id = AddThree(site);
        var host = site.Open();

        var first = await host.Page($"/stories/{id}/pages/1");
        var last = await host.Page($"/stories/{id}/pages/3");

        Assert.Empty(first.AllById("read-prev"));
        Assert.Single(first.AllById("read-next"));
        Assert.Single(last.AllById("read-prev"));
        Assert.Empty(last.AllById("read-next"));
        Assert.Equal("Seite 3 von 3", last.ById("read-page-number").Text());
    }

    [Theory]
    [InlineData("preschool/fox/pages/0")]
    [InlineData("preschool/fox/pages/4")]
    [InlineData("preschool/fox/pages/-1")]
    [InlineData("preschool/fox/pages/two")]
    [InlineData("preschool/fox/pages/99999999999")]
    [InlineData("preschool/wolf/pages/1")]
    public async Task ReadPage_UnknownStoryOrPage_Is404(string path)
    {
        using var site = new StoreTestSite();
        AddThree(site);
        var host = site.Open();

        var response = await host.Client.GetAsync("/stories/" + path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ReadPage_Template_ShowsNoRawTokens()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "play", "{name} Plays");
        var host = site.Open(english: true);

        var document = await host.Page($"/stories/{id}/pages/1");

        Assert.Equal("Kim went out to play.", document.ById("read-page-text").Text());
        Assert.DoesNotContain("{", document.ById("read-title").Text());
    }

    [Fact]
    public async Task ReadPage_DraftInDevelopment_IsShownWithDraftMark()
    {
        using var site = new StoreTestSite { TemplateFolder = "templates-draft" };
        var id = site.AddTemplate("preschool", "secret", "{name} and the Dragon");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}/pages/1");

        Assert.NotEmpty(document.ById("read-draft").Text());
    }

    [Fact]
    public async Task ReadPage_DraftOutsideDevelopment_Is404()
    {
        using var site = new StoreTestSite { TemplateFolder = "templates-draft" };
        var id = site.AddTemplate("preschool", "secret", "{name} and the Dragon");
        var host = site.Open(environment: "Production");

        var response = await host.Client.GetAsync($"/stories/{id}/pages/1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ProductPage_LinksToTheFirstPage()
    {
        using var site = new StoreTestSite();
        var id = AddThree(site);
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        Assert.Equal($"/stories/{id}/pages/1", document.ById("product-read-link").GetAttribute("href"));
    }

    [Fact]
    public async Task ReadPage_SameText_HasMorePagesForYoungerReaders()
    {
        using var site = new StoreTestSite();
        var body = StoreTestSite.Body(6, 50);
        var young = site.Add("preschool", "long", "Long", body: body);
        var old = site.Add("age15-18", "long", "Long", body: body);
        var host = site.Open(english: true);

        var youngPage = await host.Page($"/stories/{young}/pages/1");
        var oldPage = await host.Page($"/stories/{old}/pages/1");

        Assert.Equal("Page 1 of 8", youngPage.ById("read-page-number").Text());
        Assert.Equal("Page 1 of 1", oldPage.ById("read-page-number").Text());
    }

    [Fact]
    public async Task FontSize_ShrinksWithAge_AndIsClearlyBiggerForTheYoungest()
    {
        using var site = new StoreTestSite();
        string[] ages = ["preschool", "class1-4", "age11-14", "age15-18"];
        var ids = ages.Select(age => site.Add(age, "one", "One")).ToArray();
        var host = site.Open();

        var sizes = new List<double>();
        foreach (var id in ids)
        {
            sizes.Add(Size((await host.Page($"/stories/{id}/pages/1")).ById("read-page-text")));
        }

        Assert.Equal(sizes.OrderByDescending(s => s), sizes);
        Assert.Equal(4, sizes.Distinct().Count());
        Assert.True(sizes[0] >= sizes[2] * 1.35, "Preschool text is not clearly bigger.");
    }

    [Theory]
    [InlineData("preschool")]
    [InlineData("class1-4")]
    [InlineData("age11-14")]
    [InlineData("age15-18")]
    public async Task FontSize_IsTheSameInPreviewSampleAndPageView(string age)
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate(age, "play", "{name} Plays");
        var host = site.Open();

        var read = Size((await host.Page($"/stories/{id}/pages/1")).ById("read-page-text"));
        var sample = Size((await host.Page($"/stories/{id}")).ById("product-sample"));
        var preview = Size(await Preview(host, id));

        Assert.Equal(read, sample);
        Assert.Equal(read, preview);
    }
}

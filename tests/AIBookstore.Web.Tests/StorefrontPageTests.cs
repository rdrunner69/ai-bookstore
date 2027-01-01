using System.Net;
using System.Text.RegularExpressions;
using AIBookstore.Application.Stories;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Web.Tests;

/// <summary>Landing page (#41) and story library (#24). data-testid attributes are the contract.</summary>
public class StorefrontPageTests
{
    private static readonly StoryInfo Lion = new("preschool/lion", "The Lion and the Mouse", "preschool", false);
    private static readonly StoryInfo Hen = new("preschool/hen", "The Little Red Hen", "preschool", false);
    private static readonly StoryInfo Carp = new("class1-4/carp", "Kenneth and the Carp", "class1-4", false);

    // The assertions here are about English wording, so the client sends the English culture cookie.
    private static WebTestHost StartWith(IStoryCatalog catalog)
    {
        var host = WebTestHost.Start("Normal", b => b.ConfigureTestServices(s => s.AddSingleton(catalog)));
        host.Client.UseEnglish();
        return host;
    }

    private static async Task<(string Raw, IHtmlDocument Document)> GetPage(WebTestHost host, string url)
    {
        var response = await host.Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var raw = await response.Content.ReadAsStringAsync();
        return (raw, new HtmlParser().ParseDocument(raw));
    }

    private static IElement ByTestId(IParentNode parent, string testId) =>
        Assert.Single(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    private static string[] ListedTitles(IHtmlDocument document) =>
        ByTestId(document, "story-list")
            .QuerySelectorAll("[data-testid='story-item']")
            .Select(item => ByTestId(item, "story-title").TextContent.Trim())
            .Order(StringComparer.Ordinal)
            .ToArray();

    // T1
    [Fact]
    public async Task GetRoot_Parent_ReturnsHtmlPageWithOneHeadlineAboutBooks()
    {
        using var host = StartWith(new FakeStoryCatalog());

        var (_, document) = await GetPage(host, "/");

        var headline = ByTestId(document, "landing-headline");
        Assert.Equal("H1", headline.TagName);
        Assert.Single(document.QuerySelectorAll("h1"));
        Assert.Matches("(?i)book|stor", headline.TextContent);
        Assert.False(string.IsNullOrWhiteSpace(document.Title));
    }

    // T2
    [Fact]
    public async Task GetRoot_Parent_LinksToStoryLibrary()
    {
        using var host = StartWith(new FakeStoryCatalog());

        var (_, document) = await GetPage(host, "/");

        var link = ByTestId(document, "landing-library-link");
        Assert.Equal("A", link.TagName);
        Assert.Equal("/stories", link.GetAttribute("href"));
        Assert.False(string.IsNullOrWhiteSpace(link.TextContent));
    }

    // T3
    [Fact]
    public async Task GetRoot_Parent_ShowsPrivacyNoteAboutChildsName()
    {
        using var host = StartWith(new FakeStoryCatalog());

        var (_, document) = await GetPage(host, "/");

        var note = ByTestId(document, "privacy-note").TextContent;
        Assert.Contains("child", note, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name", note, StringComparison.OrdinalIgnoreCase);
    }

    // T4
    [Fact]
    public async Task GetRoot_Parent_ShowsNoInventedReviewsOrPrices()
    {
        using var host = StartWith(new FakeStoryCatalog());

        var (_, document) = await GetPage(host, "/");

        // Without the real page the checks below would prove nothing.
        ByTestId(document, "landing-headline");
        var text = document.Body!.TextContent;
        Assert.DoesNotMatch(@"(?i)[€$£]\s*\d|\d\s*(€|£|\$|EUR\b|USD\b|GBP\b)", text);
        Assert.DoesNotMatch(
            @"(?i)testimonial|★|\brated\b|\bratings?\b|\d[\d,.]*\+?\s*(happy\s+)?(reviews|customers|parents|families|books sold)",
            text);
        Assert.Empty(document.QuerySelectorAll("blockquote"));
    }

    // T5
    [Theory]
    [InlineData("/stories")]
    [InlineData("/stories?ageGroup=")]
    public async Task GetStories_NoAgeGroup_ListsEveryCatalogTitle(string url)
    {
        var catalog = new FakeStoryCatalog(Lion, Hen, Carp);
        using var host = StartWith(catalog);

        var (_, document) = await GetPage(host, url);

        Assert.Equal(new[] { Carp.Title, Lion.Title, Hen.Title }, ListedTitles(document));
        Assert.Null(Assert.Single(catalog.RequestedAgeGroups));
        Assert.Empty(document.QuerySelectorAll("[data-testid='story-empty']"));
    }

    // T6
    [Theory]
    [InlineData("preschool", new[] { "The Lion and the Mouse", "The Little Red Hen" })]
    [InlineData("class1-4", new[] { "Kenneth and the Carp" })]
    public async Task GetStories_AgeGroup_PassesFilterToCatalogAndShowsOnlyThose(string ageGroup, string[] expected)
    {
        var catalog = new FakeStoryCatalog(Lion, Hen, Carp);
        using var host = StartWith(catalog);

        var (_, document) = await GetPage(host, $"/stories?ageGroup={ageGroup}");

        Assert.Equal(ageGroup, Assert.Single(catalog.RequestedAgeGroups));
        Assert.Equal(expected, ListedTitles(document));
    }

    // T7
    [Fact]
    public async Task GetStories_UnknownAgeGroup_Returns200WithEmptyState()
    {
        using var host = StartWith(new FakeStoryCatalog(Lion, Carp));

        var (_, document) = await GetPage(host, "/stories?ageGroup=grown-ups");

        Assert.False(string.IsNullOrWhiteSpace(ByTestId(document, "story-empty").TextContent));
        Assert.Empty(document.QuerySelectorAll("[data-testid='story-item']"));
    }

    // T8
    [Fact]
    public async Task GetStories_TitleWithMarkup_IsHtmlEncodedOnce()
    {
        const string title = "Tom <script>alert(1)</script> & \"Friends\"";
        using var host = StartWith(new FakeStoryCatalog(new StoryInfo("preschool/tom", title, "preschool", false)));

        var (raw, document) = await GetPage(host, "/stories");

        Assert.DoesNotContain("<script>alert(1)", raw, StringComparison.OrdinalIgnoreCase);
        // Equal text after parsing also rules out stripping and double encoding.
        Assert.Equal(title, Assert.Single(ListedTitles(document)));
    }

    // T9
    [Theory]
    [InlineData("/stories")]
    [InlineData("/stories?ageGroup=preschool")]
    [InlineData("/stories?ageGroup=grown-ups")]
    public async Task GetStories_AnyFilter_SaysAgeLabelsAreNotYetReviewed(string url)
    {
        using var host = StartWith(new FakeStoryCatalog(Lion, Carp));

        var (_, document) = await GetPage(host, url);

        var notice = ByTestId(document, "age-review-notice").TextContent;
        Assert.Matches(@"(?i)\bage\b", notice);
        Assert.Matches(@"(?i)not\s+yet\s+(been\s+)?(reviewed|checked)", notice);
    }

    // T10: no fake, so the application's own catalog registration and path setting are exercised.
    [Fact]
    public async Task GetStories_ConfiguredLibraryPath_ListsStoriesFromThatFolder()
    {
        var library = Directory.CreateTempSubdirectory("aibookstore-web-");
        try
        {
            var folder = library.CreateSubdirectory("preschool");
            File.WriteAllText(
                Path.Combine(folder.FullName, "owl.txt"),
                "TITLE: The Owl on the Shelf\nAGE: preschool\n---\nThe owl woke up.\n");
            using var host = WebTestHost.Start("Normal", b => b.UseSetting("Stories:LibraryPath", library.FullName));

            var (_, document) = await GetPage(host, "/stories");

            Assert.Equal(new[] { "The Owl on the Shelf" }, ListedTitles(document));
        }
        finally
        {
            library.Delete(recursive: true);
        }
    }
}

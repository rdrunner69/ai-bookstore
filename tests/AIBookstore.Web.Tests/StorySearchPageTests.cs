using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>
/// Story search and filters on /stories (#48, design sections 3 and 4). Free text is a POST so it
/// stays out of URLs and logs; closed filters are GET. data-testid attributes are the contract.
/// </summary>
public class StorySearchPageTests
{
    private static readonly string[] ControlledTags =
        ["animals", "nature", "adventure", "friendship", "bedtime", "family", "fantasy", "fairy-tale", "humour", "rhyme", "seasons"];

    private static StoreTestSite Sample()
    {
        var site = new StoreTestSite();
        site.Add("preschool", "cave", "Die Bärenhöhle", "animals");
        site.Add("preschool", "mouse", "Die Feldmaus", "animals,friendship");
        site.Add("class1-4", "river", "Der große Fluss", "nature");
        site.Add("class1-4", "fox", "The Clever Fox", "animals");
        return site;
    }

    private static string[] Sorted(IHtmlDocument document) => document.Titles().Order(StringComparer.Ordinal).ToArray();

    // T1
    [Theory]
    [InlineData("bärenhöhle", "Die Bärenhöhle")]
    [InlineData("BARENHOHLE", "Die Bärenhöhle")]
    [InlineData("Baerenhoehle", "Die Bärenhöhle")]
    [InlineData("GROSSE", "Der große Fluss")]
    [InlineData("maus", "Die Feldmaus")]
    [InlineData("  clever ", "The Clever Fox")]
    public async Task Search_TitleText_IgnoresCaseUmlautsAndFindsPartsOfWords(string query, string expected)
    {
        using var site = Sample();
        var host = site.Open();

        var document = await host.Search(query);

        Assert.Equal(new[] { expected }, document.Titles());
    }

    // T2: the tag's label in either language finds the story, whatever the page language is.
    [Theory]
    [InlineData("friendship", false)]
    [InlineData("Freundschaft", false)]
    [InlineData("freundschaft", true)]
    [InlineData("Friendship", true)]
    public async Task Search_TagName_FindsTaggedStoriesInBothLanguages(string query, bool english)
    {
        using var site = Sample();
        var host = site.Open(english);

        var document = await host.Search(query);

        Assert.Equal(new[] { "Die Feldmaus" }, document.Titles());
    }

    // T3
    [Fact]
    public async Task Search_MatchInTitleAndInTag_ListsTitleMatchFirst()
    {
        using var site = new StoreTestSite();
        site.Add("preschool", "a", "Anna and the Boat", "adventure");
        site.Add("preschool", "z", "Zoo Adventure");
        var host = site.Open(english: true);

        var document = await host.Search("adventure");

        Assert.Equal(new[] { "Zoo Adventure", "Anna and the Boat" }, document.Titles());
    }

    // T4
    [Fact]
    public async Task Search_Query_StaysInTheSearchBoxAndIsEncoded()
    {
        const string query = "\"><script>alert(1)</script>";
        using var site = Sample();
        var host = site.Open();

        var document = await host.Search(query);

        Assert.Equal(query, Assert.IsAssignableFrom<IHtmlInputElement>(document.ById("search-input")).Value);
        Assert.DoesNotContain(document.QuerySelectorAll("script"), s => s.TextContent.Contains("alert(1)"));
        document.ById("story-empty");
    }

    // T5: a parent may type the child's name.
    [Theory]
    [InlineData("Normal")]
    [InlineData("Debug")]
    public async Task Search_Query_NeverReachesAUrlOrTheLog(string mode)
    {
        const string secret = "Zebulonia";
        using var site = new StoreTestSite();
        for (var i = 0; i < 60; i++) site.Add("preschool", $"s{i:00}", $"{secret} tale {i:00}");
        var host = site.Open(mode: mode);

        var document = await host.Search(secret);

        Assert.NotEmpty(document.Titles());
        Assert.All(
            document.QuerySelectorAll("a[href], form[action]"),
            e => Assert.DoesNotContain(secret, e.GetAttribute("href") ?? e.GetAttribute("action"), StringComparison.OrdinalIgnoreCase));
        Assert.All(host.Sink.Events, e =>
        {
            var logged = e.RenderMessage() + string.Join(' ', e.Properties.Values) + e.Exception;
            Assert.DoesNotContain(secret, logged, StringComparison.OrdinalIgnoreCase);
        });
    }

    // T6
    [Fact]
    public async Task Search_PostWithoutAntiforgeryToken_IsRejected()
    {
        using var site = Sample();
        var host = site.Open();

        var response = await host.Client.PostAsync(
            "/stories", new FormUrlEncodedContent(new Dictionary<string, string> { ["q"] = "fox" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // T7
    [Theory]
    [InlineData("/stories?tag=animals", new[] { "Die Bärenhöhle", "Die Feldmaus", "The Clever Fox" })]
    [InlineData("/stories?ageGroup=preschool&tag=animals", new[] { "Die Bärenhöhle", "Die Feldmaus" })]
    [InlineData("/stories?ageGroup=class1-4&tag=animals", new[] { "The Clever Fox" })]
    [InlineData("/stories?ageGroup=class1-4&tag=friendship", new string[0])]
    [InlineData("/stories?tag=no-such-tag", new string[0])]
    public async Task GetStories_AgeAndTagFilter_ShowsOnlyStoriesMatchingBoth(string url, string[] expected)
    {
        using var site = Sample();
        site.Add("preschool", "boat", "Das Boot", "nature");
        var host = site.Open();

        var document = await host.Page(url);

        Assert.Equal(expected, Sorted(document));
        Assert.Equal(expected.Length == 0 ? 1 : 0, document.AllById("story-empty").Length);
    }

    // T8
    [Fact]
    public async Task Search_FromAFilteredPage_CombinesTextAgeAndTag()
    {
        using var site = Sample();
        site.Add("class1-4", "mole", "Die Wühlmaus", "animals");
        site.Add("preschool", "boat", "Die Maus im Boot", "adventure");
        var host = site.Open();

        var document = await host.Search("maus", "/stories?ageGroup=preschool&tag=animals");

        Assert.Equal(new[] { "Die Feldmaus" }, document.Titles());
    }

    // T9
    [Fact]
    public async Task GetStories_TagFilter_OffersTheControlledTagsAndKeepsTheSelection()
    {
        using var site = Sample();
        var host = site.Open();

        var document = await host.Page("/stories?tag=nature");

        var select = Assert.IsAssignableFrom<IHtmlSelectElement>(document.ById("tag-filter"));
        Assert.Equal("tag", select.Name);
        Assert.Equal("nature", select.Value);
        Assert.Equal("get", select.Form?.Method, ignoreCase: true);
        Assert.Equal(
            ControlledTags.Order(StringComparer.Ordinal),
            select.Options.Select(o => o.Value).Where(v => v.Length > 0).Order(StringComparer.Ordinal));
        Assert.Single(document.QuerySelectorAll($"label[for='{select.Id}']"));
    }

    // T10
    [Theory]
    [InlineData(false, "Tiere", "Freundschaft")]
    [InlineData(true, "Animals", "Friendship")]
    public async Task GetStories_TagFilter_LabelsTagsInThePageLanguage(bool english, string animals, string friendship)
    {
        using var site = Sample();
        var host = site.Open(english);

        var document = await host.Page("/stories");

        var select = document.ById("tag-filter");
        Assert.Equal(animals, select.QuerySelector("option[value='animals']")?.TextContent.Trim());
        Assert.Equal(friendship, select.QuerySelector("option[value='friendship']")?.TextContent.Trim());
    }

    // T11
    [Fact]
    public async Task Search_NoMatch_ShowsEmptyStateWithWayBackInBothLanguages()
    {
        var messages = new List<string>();
        var labels = new List<string>();
        foreach (var english in new[] { false, true })
        {
            using var site = Sample();
            var host = site.Open(english);

            var document = await host.Search("xylophone");

            Assert.Empty(document.Titles());
            var empty = document.ById("story-empty");
            Assert.NotNull(empty.QuerySelector("a[href='/stories']"));
            messages.Add(empty.Text());
            var id = document.ById("search-input").Id;
            labels.Add(Assert.Single(document.QuerySelectorAll($"label[for='{id}']")).TextContent.Trim());
        }

        Assert.NotEqual(messages[0], messages[1]);
        Assert.NotEqual(labels[0], labels[1]);
        Assert.All(labels, l => Assert.NotEmpty(l));
    }

    // T12
    [Fact]
    public async Task GetStories_ManyStories_PagesThroughEveryStoryOnceKeepingFilters()
    {
        using var site = new StoreTestSite();
        var expected = Enumerable.Range(0, 60).Select(i => $"Story {i:00}").ToArray();
        for (var i = 0; i < 60; i++) site.Add("preschool", $"s{i:00}", expected[i], "animals");
        site.Add("class1-4", "other", "Story 99", "animals");
        var host = site.Open();

        var document = await host.Page("/stories?ageGroup=preschool&tag=animals");

        Assert.InRange(document.Titles().Length, 1, 48);
        Assert.Empty(document.AllById("pager-prev"));
        var seen = new List<string>(document.Titles());
        for (var i = 0; i < 60 && document.AllById("pager-next").Length > 0; i++)
        {
            document = await host.Next(document.ById("pager-next"));
            document.ById("pager-prev");
            seen.AddRange(document.Titles());
        }

        Assert.Equal(expected, seen);
    }

    // T13
    [Fact]
    public async Task Search_ManyMatches_PagesThroughEveryMatchOnce()
    {
        using var site = new StoreTestSite();
        var expected = Enumerable.Range(0, 60).Select(i => $"Owl {i:00}").ToArray();
        for (var i = 0; i < 60; i++) site.Add("preschool", $"s{i:00}", expected[i]);
        site.Add("preschool", "other", "The Hen");
        var host = site.Open();

        var document = await host.Search("owl");

        Assert.InRange(document.Titles().Length, 1, 48);
        var seen = new List<string>(document.Titles());
        for (var i = 0; i < 60 && document.AllById("pager-next").Length > 0; i++)
        {
            document = await host.Next(document.ById("pager-next"));
            seen.AddRange(document.Titles());
        }

        Assert.Equal(expected, seen);
    }

    // T14
    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("abc")]
    [InlineData("99999999999")]
    public async Task GetStories_NonsensePageNumber_ShowsTheFirstPage(string page)
    {
        using var site = new StoreTestSite();
        for (var i = 0; i < 60; i++) site.Add("preschool", $"s{i:00}", $"Story {i:00}");
        var host = site.Open();

        var document = await host.Page($"/stories?page={page}");

        var titles = document.Titles();
        Assert.InRange(titles.Length, 1, 48);
        Assert.Equal("Story 00", titles[0]);
    }

    // T15
    [Fact]
    public async Task Search_DraftTemplate_IsNotFound()
    {
        using var site = new StoreTestSite { TemplateFolder = "templates-draft" };
        site.Add("preschool", "fox", "The Fox");
        site.AddTemplate("preschool", "draft", "{name} and the Fox");
        var host = site.Open();

        var document = await host.Search("fox");

        Assert.Equal(new[] { "The Fox" }, document.Titles());
    }

    // T16
    [Fact]
    public async Task GetStories_ListedStory_LinksToItsProductPage()
    {
        using var site = new StoreTestSite();
        var id = site.Add("class1-4", "fox", "The Clever Fox");
        var host = site.Open();

        var document = await host.Page("/stories");

        var link = document.ById("story-item").ById("story-link");
        Assert.Equal($"/stories/{id}", link.GetAttribute("href"));
    }
}

using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>
/// Product page /stories/{id} (#49, design sections 3 and 7). The id is the catalog id, which
/// contains a slash. Everything shown is derived from the story file.
/// </summary>
public class ProductPageTests
{
    private static string[] PageSizes(IHtmlDocument document) =>
        document.AllById("product-page-size").Select(e => e.GetAttribute("data-pages") ?? "").ToArray();

    private static int Offered(IHtmlDocument document, string option) => document.AllById("option-" + option).Length;

    private static string[] Values(IElement option) =>
        option.QuerySelectorAll("option[value], input[value]:not([type='hidden'])")
            .Select(e => e.GetAttribute("value")!)
            .Where(v => v.Length > 0)
            .ToArray();

    // T1
    [Theory]
    [InlineData(false, "Tiere", "Freundschaft")]
    [InlineData(true, "Animals", "Friendship")]
    public async Task GetProduct_KnownStory_ShowsTitleAgeAndThemeTagsInThePageLanguage(
        bool english, string animals, string friendship)
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "mouse", "Die Feldmaus", "animals,friendship");
        var host = site.Open(english);
        var ageLabel = (await host.Page("/stories")).QuerySelector("option[value='preschool']")!.TextContent.Trim();

        var document = await host.Page($"/stories/{id}");

        Assert.Equal("Die Feldmaus", document.ById("product-title").Text());
        Assert.Equal("H1", document.ById("product-title").TagName);
        Assert.Equal(ageLabel, document.ById("product-age").Text());
        // The age group and public-domain are bookkeeping, not themes.
        var tags = document.ById("product-tags").AllById("product-tag");
        Assert.Equal(new[] { "animals", "friendship" }, tags.Select(t => t.GetAttribute("data-tag")));
        Assert.Equal(new[] { animals, friendship }, tags.Select(t => t.Text()));
        Assert.NotNull(document.ById("breadcrumbs").QuerySelector("a[href='/stories']"));
    }

    // T2
    [Fact]
    public async Task GetProduct_StoryWithoutThemeTags_ShowsNoTags()
    {
        using var site = new StoreTestSite();
        var id = site.Add("class1-4", "plain", "A Plain Tale");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        document.ById("product-title");
        Assert.Empty(document.AllById("product-tag"));
    }

    // T3
    [Fact]
    public async Task GetProduct_Story_ShowsItsWordCount()
    {
        using var site = new StoreTestSite();
        var id = site.Add("class1-4", "long", "Counting", body: StoreTestSite.Body(20, 45));
        var host = site.Open(english: true);

        var document = await host.Page($"/stories/{id}");

        var count = document.ById("product-word-count").Text();
        Assert.Equal("900", Regex.Replace(Regex.Match(count, @"\d[\d.,\u00a0]*").Value, @"\D", ""));
    }

    // T4: design section 7. Sizes are N = text + title, dedication, imprint, with limited art pages.
    [Theory]
    [InlineData("class1-4", 36, 45, new[] { "32" })]
    [InlineData("preschool", 20, 40, new[] { "32" })]
    public async Task GetProduct_StoryLength_OffersOnlyThePageSizesThatFit(
        string age, int paragraphs, int words, string[] expected)
    {
        using var site = new StoreTestSite();
        var id = site.Add(age, "sized", "Sized", body: StoreTestSite.Body(paragraphs, words));
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        Assert.Equal(expected, PageSizes(document));
        Assert.Equal(expected, Values(document.ById("option-page-count")));
        Assert.Empty(document.AllById("product-no-size"));
    }

    // T7: printed books have at least 32 pages; a shorter story is offered no size at all.
    [Theory]
    [InlineData("preschool", 6, 30)]
    [InlineData("class1-4", 16, 45)]
    public async Task GetProduct_StoryThatOnlyFilled16Pages_OffersNoPageCount(string age, int paragraphs, int words)
    {
        using var site = new StoreTestSite();
        var id = site.Add(age, "short", "Short", body: StoreTestSite.Body(paragraphs, words));
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        Assert.Empty(PageSizes(document));
        Assert.Equal(0, Offered(document, "page-count"));
        Assert.Contains("zu kurz", document.ById("product-no-size").Text());
    }

    // T5
    [Fact]
    public async Task GetProduct_StoryTooLongForAnyBook_SaysSoAndOffersNoPageCount()
    {
        using var site = new StoreTestSite();
        var id = site.Add("class1-4", "huge", "Huge", body: StoreTestSite.Body(140, 45));
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        Assert.NotEmpty(document.ById("product-no-size").Text());
        Assert.Empty(PageSizes(document));
        Assert.Equal(0, Offered(document, "page-count"));
    }

    // T6
    [Theory]
    [InlineData("preschool", 1)]
    [InlineData("class1-4", 1)]
    [InlineData("age11-14", 0)]
    [InlineData("age15-18", 0)]
    public async Task GetProduct_AgeGroup_OffersLargePrintOnlyForYoungReaders(string age, int largePrint)
    {
        using var site = new StoreTestSite();
        var id = site.Add(age, "one", "One");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        document.ById("product-options");
        Assert.Equal(largePrint, Offered(document, "large-print"));
        Assert.Equal(1, Offered(document, "cover-theme"));
        Assert.Equal(1, Offered(document, "dedication"));
    }

    // T7
    [Fact]
    public async Task GetProduct_Options_AreClosedChoicesWithoutScript()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "one", "One");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        Assert.Equal(
            new[] { "castle", "forest", "meadow", "ocean", "space" },
            Values(document.ById("option-cover-theme")).Select(v => v.ToLowerInvariant()).Order(StringComparer.Ordinal));
        // Dedications are preset sentences, never free text.
        var dedication = document.ById("option-dedication");
        Assert.NotEmpty(Values(dedication));
        Assert.Empty(dedication.QuerySelectorAll("textarea, input[type='text'], input:not([type])"));
        Assert.All(
            document.ById("product-options").QuerySelectorAll("select, input:not([type='hidden']):not([type='submit'])"),
            c => Assert.True(
                c.Closest("label") is not null || document.QuerySelector($"label[for='{c.Id}']") is not null,
                $"Unlabelled control: {c.OuterHtml}"));
    }

    // T8: companion and colour also need a template that declares the token, which none can yet.
    [Theory]
    [InlineData("animals")]
    [InlineData("adventure")]
    public async Task GetProduct_TagsWithoutTemplateToken_OffersNoCompanionOrColour(string tag)
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "pet", "{name} and the Dog", tag);
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        document.ById("product-options");
        Assert.Equal(0, Offered(document, "companion"));
        Assert.Equal(0, Offered(document, "colour"));
    }

    // T9
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetProduct_Template_OffersNameAndWordingAndLinksToPersonalise(bool english)
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "fox", "{name} and the Fox");
        var host = site.Open(english);

        var document = await host.Page($"/stories/{id}");

        var title = document.ById("product-title").Text();
        Assert.DoesNotContain("{", title);
        Assert.EndsWith("and the Fox", title);
        Assert.Equal(1, Offered(document, "name"));
        Assert.Equal(1, Offered(document, "wording"));
        var link = document.ById("product-personalise-link");
        Assert.Equal("A", link.TagName);
        Assert.Equal("/personalise", link.GetAttribute("href")!.Split('?')[0]);
        // A name must never travel in a URL.
        Assert.All(
            document.QuerySelectorAll("form"),
            f => Assert.False(
                f.QuerySelector("[name='childName']") is not null
                && !string.Equals(f.GetAttribute("method"), "post", StringComparison.OrdinalIgnoreCase)));
    }

    // T10
    [Fact]
    public async Task GetProduct_NotATemplate_OffersNoNameAndNoPersonaliseLink()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "classic", "A Classic");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        document.ById("product-title");
        Assert.Equal(0, Offered(document, "name"));
        Assert.Equal(0, Offered(document, "wording"));
        Assert.Empty(document.AllById("product-personalise-link"));
    }

    // T11
    [Theory]
    [InlineData("/stories/preschool/nothing")]
    [InlineData("/stories/preschool")]
    [InlineData("/stories/nothing")]
    [InlineData("/stories/preschool/broken")]
    [InlineData("/stories/preschool/..%2f..%2fsecret")]
    public async Task GetProduct_UnknownOrUnreadableStory_ReturnsFriendly404InBothLanguages(string url)
    {
        var messages = new List<string>();
        foreach (var english in new[] { false, true })
        {
            using var site = new StoreTestSite();
            // No AGE line: the catalog skips this file.
            site.Add("preschool", "broken", "Broken\nAGE: none");
            var host = site.Open(english);

            var document = await host.Page(url, HttpStatusCode.NotFound);

            var message = document.ById("product-not-found");
            Assert.NotNull(message.QuerySelector("a[href='/stories']"));
            messages.Add(message.Text());
        }

        Assert.NotEqual(messages[0], messages[1]);
    }

    // T12
    [Fact]
    public async Task GetProduct_DraftTemplateOutsideDevelopment_Returns404WithoutItsTitle()
    {
        using var site = new StoreTestSite { TemplateFolder = "templates-draft" };
        var id = site.AddTemplate("preschool", "secret", "{name} and the Unreviewed Dragon");
        var host = site.Open(environment: "Production");

        var document = await host.Page($"/stories/{id}", HttpStatusCode.NotFound);

        document.ById("product-not-found");
        Assert.DoesNotContain("Unreviewed Dragon", document.DocumentElement.TextContent);
    }

    // T13
    [Fact]
    public async Task GetProduct_DraftTemplateInDevelopment_IsShownAndLabelledDraft()
    {
        using var site = new StoreTestSite { TemplateFolder = "templates-draft" };
        var id = site.AddTemplate("preschool", "secret", "{name} and the Unreviewed Dragon");
        var host = site.Open();

        var document = await host.Page($"/stories/{id}");

        Assert.NotEmpty(document.ById("product-draft").Text());
    }

    // T14
    [Fact]
    public async Task GetProduct_ApprovedStoryOutsideDevelopment_IsServedWithoutDraftLabel()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "ok", "Approved");
        var host = site.Open(environment: "Production");

        var document = await host.Page($"/stories/{id}");

        Assert.Equal("Approved", document.ById("product-title").Text());
        Assert.Empty(document.AllById("product-draft"));
    }
}

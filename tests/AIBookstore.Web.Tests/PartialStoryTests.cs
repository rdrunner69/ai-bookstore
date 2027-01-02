using AngleSharp.Html.Dom;

namespace AIBookstore.Web.Tests;

/// <summary>#61: a partly translated story says so and marks each paragraph left in English.</summary>
public class PartialStoryTests
{
    private const string English = "The owl flew home.";

    private static string Add(StoreTestSite site, string extra = "PARTIAL: 2\n")
    {
        var id = site.Add("preschool", "fox", "The Fox", body: $"The fox ran.\n\n{English}\n");
        site.AddVariant(id, "Der Fuchs", $"Der Fuchs lief.\n\n{English}\n", extra);
        return id;
    }

    private static void AssertMarked(IHtmlDocument page, string testId)
    {
        Assert.NotEmpty(page.ById("translation-partial").Text());
        var original = page.ById("original-paragraph");
        Assert.Equal(English, original.Text());
        Assert.Equal("en", original.GetAttribute("lang"));
        Assert.NotEmpty(original.GetAttribute("data-mark")!);
        Assert.Equal(2, page.ById(testId).QuerySelectorAll("p").Length);
    }

    [Fact]
    public async Task ProductAndReadPage_PartialStory_MarkTheEnglishParagraph()
    {
        using var site = new StoreTestSite();
        var id = Add(site);
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");

        AssertMarked(product, "product-sample");
        AssertMarked(await host.Page($"/stories/{id}/pages/1"), "read-page-text");
        Assert.Equal("Englisch", product.ById("original-paragraph").GetAttribute("data-mark"));
    }

    [Fact]
    public async Task ProductPage_OriginalShownAsIs_HasNoMarks()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "Der Fuchs", body: "Der Fuchs lief.\n");
        var host = site.Open(english: true);

        var product = await host.Page($"/stories/{id}");

        Assert.Empty(product.AllById("translation-partial"));
        Assert.Empty(product.AllById("original-paragraph"));
    }

    [Fact]
    public async Task ProductPage_FullyTranslatedStory_HasNoMarks()
    {
        using var site = new StoreTestSite();
        var id = Add(site, "");
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");

        Assert.Empty(product.AllById("translation-partial"));
        Assert.Empty(product.AllById("original-paragraph"));
    }

    [Fact]
    public async Task ProductPage_TitleLeftInEnglish_IsMarkedAsEnglish()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "fox", "The Fox", body: "The fox ran.\n");
        site.AddVariant(id, "The Fox", "Der Fuchs lief.\n", "PARTIAL: 0\n");
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");

        Assert.Equal("en", product.ById("product-title").GetAttribute("lang"));
        Assert.NotEmpty(product.ById("translation-partial").Text());
    }

    [Fact]
    public async Task Preview_PartialStory_MarksTheEnglishParagraph()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "play", "{name} Plays");
        // The helper takes no header lines of its own, so the mark rides in behind the title.
        site.AddTemplateVariant(id, "{name} spielt\nPARTIAL: 1", "{name} went out to play.\n");
        var host = site.Open();

        var form = (await host.Page("/personalise")).ById("personalise-form");
        var fields = StorePages.FormFields(form);
        fields["childName"] = "Mia";
        fields["storyId"] = id;
        var preview = await StorePages.ReadPage(
            await host.Client.PostAsync("/personalise", new FormUrlEncodedContent(fields)));

        Assert.NotEmpty(preview.ById("translation-partial").Text());
        Assert.Equal("Mia went out to play.", preview.ById("original-paragraph").Text());
        Assert.Equal("en", preview.ById("original-paragraph").GetAttribute("lang"));
    }
}

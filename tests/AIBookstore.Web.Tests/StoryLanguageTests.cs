namespace AIBookstore.Web.Tests;

/// <summary>#61: pages show the variant for the site language and say when they cannot.</summary>
public class StoryLanguageTests
{
    private static string AddFox(StoreTestSite site, string extra = "")
    {
        var id = site.Add("preschool", "fox", "The Fox", body: StoreTestSite.Body(14, 35));
        site.AddVariant(id, "Der Fuchs", "Der Fuchs lief.\n\n[page]\n\nDer Fuchs schlief.\n", extra);
        return id;
    }

    private static async Task<AngleSharp.Html.Dom.IHtmlDocument> Preview(WebTestHost host, string id)
    {
        var form = (await host.Page("/personalise")).ById("personalise-form");
        var fields = StorePages.FormFields(form);
        fields["childName"] = "Mia";
        fields["storyId"] = id;
        return await StorePages.ReadPage(await host.Client.PostAsync("/personalise", new FormUrlEncodedContent(fields)));
    }

    [Fact]
    public async Task GermanSite_ShowsTheVariantWithTheMachineNotice()
    {
        using var site = new StoreTestSite();
        var id = AddFox(site);
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");
        var read = await host.Page($"/stories/{id}/pages/2");
        var list = await host.Page("/stories");

        Assert.Equal("Der Fuchs", product.ById("product-title").Text());
        Assert.Equal("Der Fuchs lief.", product.ById("product-sample").Text());
        Assert.Equal("Der Fuchs", read.ById("read-title").Text());
        Assert.Equal("Der Fuchs schlief.", read.ById("read-page-text").Text());
        Assert.Equal("Seite 2 von 2", read.ById("read-page-number").Text());
        Assert.Equal(["Der Fuchs"], list.Titles());
        Assert.Equal("Maschinell übersetzt, noch nicht geprüft.", product.ById("translation-machine").Text());
        Assert.Single(read.AllById("translation-machine"));
        Assert.Equal("Maschinell übersetzt", list.ById("story-translation").Text());
    }

    [Fact]
    public async Task GermanSite_WithoutAVariant_ShowsTheOriginalAndSaysSo()
    {
        using var site = new StoreTestSite();
        var id = site.Add("preschool", "owl", "The Owl");
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");
        var read = await host.Page($"/stories/{id}/pages/1");
        var list = await host.Page("/stories");

        Assert.Equal("The Owl", product.ById("product-title").Text());
        Assert.NotEmpty(product.ById("translation-fallback").Text());
        Assert.NotEmpty(read.ById("translation-fallback").Text());
        Assert.Empty(product.AllById("translation-machine"));
        Assert.Equal("Noch nicht übersetzt", list.ById("story-translation").Text());
    }

    [Fact]
    public async Task EnglishSite_ShowsTheOriginalWithoutAnyNotice()
    {
        using var site = new StoreTestSite();
        var id = AddFox(site);
        var host = site.Open(english: true);

        var product = await host.Page($"/stories/{id}");
        var list = await host.Page("/stories");

        Assert.Equal("The Fox", product.ById("product-title").Text());
        Assert.Empty(product.AllById("translation-fallback"));
        Assert.Empty(product.AllById("translation-machine"));
        Assert.Empty(list.AllById("story-translation"));
    }

    [Fact]
    public async Task ReviewedVariant_HasNoNotice()
    {
        using var site = new StoreTestSite();
        var id = AddFox(site, "TRANSLATION: reviewed\n");
        var host = site.Open();

        var product = await host.Page($"/stories/{id}");

        Assert.Equal("Der Fuchs", product.ById("product-title").Text());
        Assert.Empty(product.AllById("translation-machine"));
        Assert.Empty(product.AllById("translation-fallback"));
    }

    [Fact]
    public async Task Search_FindsTheTranslatedTitleAndText()
    {
        using var site = new StoreTestSite();
        AddFox(site);
        site.Add("preschool", "owl", "The Owl");
        var host = site.Open();

        Assert.Equal(["Der Fuchs"], (await host.Search("schlief")).Titles());
        Assert.Equal(["Der Fuchs"], (await host.Search("Fuchs")).Titles());
    }

    [Fact]
    public async Task ProductPage_OffersBookSizesForTheShownText()
    {
        using var site = new StoreTestSite();
        var id = AddFox(site); // the original fills a book, the variant has six words
        var german = site.Open();

        Assert.Empty((await german.Page($"/stories/{id}")).AllById("product-page-size"));

        german.Client.UseEnglish();
        Assert.NotEmpty((await german.Page($"/stories/{id}")).AllById("product-page-size"));
    }

    [Fact]
    public async Task Preview_PersonalisesTheVariant()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "play", "{name} Plays");
        site.AddTemplateVariant(id, "{name} spielt", "{name} ging spielen.\n");
        var host = site.Open();

        var document = await Preview(host, id);

        Assert.Equal("Mia spielt", document.ById("preview-title").Text());
        Assert.Equal("Mia ging spielen.", document.ById("preview-page").Text());
        Assert.Single(document.AllById("translation-machine"));
    }

    [Fact]
    public async Task Preview_WithoutAVariant_SaysSo()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "play", "{name} Plays");
        var host = site.Open();

        Assert.Single((await Preview(host, id)).AllById("translation-fallback"));
    }
}

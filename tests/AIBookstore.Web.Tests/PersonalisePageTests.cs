using System.Net;
using AIBookstore.Application.Stories;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace AIBookstore.Web.Tests;

/// <summary>
/// Personalise-and-preview page (#42, #43). The contract is the route /personalise and the
/// data-testid attributes; field names and wording values are read from the rendered form.
/// </summary>
public class PersonalisePageTests
{
    private const string Url = "/personalise";
    private const string Name = "Zyxqora";

    private static readonly StoryInfo Lantern = new("preschool/lantern", "{name} and the Little Lantern", "preschool", true);
    private static readonly StoryInfo Kite = new("preschool/kite", "{name} Flies a Kite", "preschool", true);
    private static readonly StoryInfo Hen = new("preschool/hen", "The Little Red Hen", "preschool", false);

    private const string LanternText =
        "TITLE: {name} and the Little Lantern\nAGE: preschool\nKIND: template\n---\n" +
        "[art: a small lantern on a snowy path]\n\n" +
        "{name} found a lantern in the snow.\n{He is|She is|They are} very brave.\n\n[page]\n\n" +
        "The owl asked {name} to carry {his|her|their} lamp home.\n\n[page]\n\n" +
        "At the door, {he|she|they} smiled at the owl.\n";

    private const string KiteText =
        "TITLE: {name} Flies a Kite\nAGE: preschool\nKIND: template\n---\n" +
        "{name} ran up the <b>big</b> hill & laughed.\n";

    private const string HenText =
        "TITLE: The Little Red Hen\nAGE: preschool\n---\nThe hen found some wheat.\n";

    private static FakeStoryCatalog Catalog()
    {
        var catalog = new FakeStoryCatalog(Lantern, Kite, Hen);
        catalog.Texts[Lantern.Id] = LanternText;
        catalog.Texts[Kite.Id] = KiteText;
        catalog.Texts[Hen.Id] = HenText;
        return catalog;
    }

    private static WebTestHost StartHost(string mode = "Normal")
    {
        var catalog = Catalog();
        var host = WebTestHost.Start(mode, b => b.ConfigureTestServices(s => s.AddSingleton<IStoryCatalog>(catalog)));
        // Wording assertions are English, so the client sends the English culture cookie.
        host.Client.UseEnglish();
        return host;
    }

    private sealed record Page(HttpResponseMessage Response, string Raw, IHtmlDocument Document);

    private static async Task<Page> Read(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        return new Page(response, raw, new HtmlParser().ParseDocument(raw));
    }

    private static IElement ByTestId(IParentNode parent, string testId) =>
        Assert.Single(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    private static void AssertAbsent(IParentNode parent, string testId) =>
        Assert.Empty(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    private static async Task<Page> GetForm(HttpClient client, string url = Url)
    {
        var page = await Read(await client.GetAsync(url));
        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        ByTestId(page.Document, "personalise-form");
        return page;
    }

    /// <summary>
    /// The fields a browser would send from the rendered form, with the given choices.
    /// A null wording leaves the form's default; a null name leaves the field out.
    /// </summary>
    private static List<KeyValuePair<string, string>> Fields(
        IHtmlDocument document, string? name, string storyId, string? wording = null)
    {
        var form = ByTestId(document, "personalise-form");
        var fields = form.QuerySelectorAll("input[type='hidden']")
            .Select(i => KeyValuePair.Create(i.GetAttribute("name")!, i.GetAttribute("value") ?? ""))
            .ToList();

        if (name is not null)
        {
            fields.Add(KeyValuePair.Create(ByTestId(form, "child-name").GetAttribute("name")!, name));
        }

        fields.Add(KeyValuePair.Create(ByTestId(form, "story-select").GetAttribute("name")!, storyId));

        var radio = wording is null
            ? Assert.Single(form.QuerySelectorAll("input[type='radio'][checked]"))
            : ByTestId(form, $"wording-{wording}");
        fields.Add(KeyValuePair.Create(radio.GetAttribute("name")!, radio.GetAttribute("value")!));
        return fields;
    }

    private static async Task<Page> Submit(
        HttpClient client, string? name, string storyId, string? wording = null)
    {
        var form = await GetForm(client);
        var content = new FormUrlEncodedContent(Fields(form.Document, name, storyId, wording));
        return await Read(await client.PostAsync(Url, content));
    }

    private static Page AssertPreview(Page page)
    {
        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        ByTestId(page.Document, "preview");
        return page;
    }

    private static string PreviewText(Page page) => string.Join(" ",
        ByTestId(page.Document, "preview")
            .QuerySelectorAll("[data-testid='preview-page']")
            .SelectMany(p => p.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private static string[] StoryValues(IHtmlDocument document) =>
        ByTestId(document, "story-select").QuerySelectorAll("option")
            .Select(o => o.GetAttribute("value") ?? "")
            .Where(v => v.Length > 0)
            .Order(StringComparer.Ordinal)
            .ToArray();

    // T1
    [Fact]
    public async Task GetPersonalise_Parent_ShowsPostFormWithNameWordingAndStory()
    {
        using var host = StartHost();

        var page = await GetForm(host.Client);

        var form = ByTestId(page.Document, "personalise-form");
        Assert.Equal("post", form.GetAttribute("method"), ignoreCase: true);
        Assert.Equal(Url, form.GetAttribute("action"));
        var name = ByTestId(form, "child-name");
        Assert.Equal("INPUT", name.TagName);
        Assert.False(string.IsNullOrWhiteSpace(name.GetAttribute("name")));
        Assert.Equal("", name.GetAttribute("value") ?? "");
        foreach (var wording in new[] { "boy", "girl", "neutral" })
        {
            Assert.Equal("radio", ByTestId(form, $"wording-{wording}").GetAttribute("type"));
        }

        Assert.Equal("SELECT", ByTestId(form, "story-select").TagName);
        Assert.Single(form.QuerySelectorAll("input[type='hidden'][name='__RequestVerificationToken']"));
    }

    // T2
    [Fact]
    public async Task GetPersonalise_Parent_DefaultsToNoPreference()
    {
        using var host = StartHost();

        var page = await GetForm(host.Client);

        var selected = Assert.Single(page.Document.QuerySelectorAll("input[type='radio'][checked]"));
        Assert.Equal("wording-neutral", selected.GetAttribute("data-testid"));
    }

    // T3
    [Fact]
    public async Task GetPersonalise_MixedCatalog_OffersOnlyTemplatedStories()
    {
        using var host = StartHost();

        var page = await GetForm(host.Client);

        Assert.Equal(new[] { Kite.Id, Lantern.Id }, StoryValues(page.Document));
        var labels = ByTestId(page.Document, "story-select").TextContent;
        Assert.Contains("Little Lantern", labels);
        Assert.Contains("Flies a Kite", labels);
        Assert.DoesNotContain("Red Hen", labels);
        Assert.DoesNotContain("{", labels);
    }

    // T4: the story (theme) choice does not depend on the wording.
    [Theory]
    [InlineData("boy")]
    [InlineData("girl")]
    [InlineData("neutral")]
    public async Task PostPersonalise_AnyWording_OffersEveryTemplatedStory(string wording)
    {
        using var host = StartHost();

        // An invalid name brings the form back.
        var page = await Submit(host.Client, "123", Kite.Id, wording);

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.Equal(new[] { Kite.Id, Lantern.Id }, StoryValues(page.Document));
    }

    // T5
    [Theory]
    [InlineData("boy", "He is", "his", "he")]
    [InlineData("girl", "She is", "her", "she")]
    [InlineData("neutral", "They are", "their", "they")]
    public async Task PostPersonalise_ValidRequest_PreviewsPersonalisedPages(
        string wording, string subject, string possessive, string pronoun)
    {
        using var host = StartHost();

        var page = AssertPreview(await Submit(host.Client, Name, Lantern.Id, wording));

        Assert.Equal("Zyxqora and the Little Lantern",
            ByTestId(page.Document, "preview-title").TextContent.Trim());
        Assert.Equal(3, ByTestId(page.Document, "preview")
            .QuerySelectorAll("[data-testid='preview-page']").Length);
        Assert.Equal(
            $"Zyxqora found a lantern in the snow. {subject} very brave. " +
            $"The owl asked Zyxqora to carry {possessive} lamp home. " +
            $"At the door, {pronoun} smiled at the owl.",
            PreviewText(page));
    }

    // T6
    [Fact]
    public async Task PostPersonalise_DefaultWording_PreviewsNeutralText()
    {
        using var host = StartHost();

        var page = AssertPreview(await Submit(host.Client, Name, Lantern.Id));

        Assert.Contains("They are very brave.", PreviewText(page));
    }

    // T7
    [Fact]
    public async Task PostPersonalise_NameWithSpaces_IsTrimmed()
    {
        using var host = StartHost();

        var page = AssertPreview(await Submit(host.Client, $"  {Name}  ", Lantern.Id));

        Assert.Equal("Zyxqora and the Little Lantern",
            ByTestId(page.Document, "preview-title").TextContent.Trim());
    }

    // T8
    [Fact]
    public async Task PostPersonalise_NameAndStoryWithMarkupCharacters_AreHtmlEncodedOnce()
    {
        using var host = StartHost();

        var page = AssertPreview(await Submit(host.Client, "O'Zyxqora", Kite.Id));

        Assert.DoesNotContain("O'Zyxqora", page.Raw);
        Assert.DoesNotContain("<b>big</b>", page.Raw);
        Assert.Equal("O'Zyxqora ran up the <b>big</b> hill & laughed.", PreviewText(page));
    }

    // T9
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("Zyxqora<script>alert(1)</script>")]
    [InlineData("Zyxqoraaaaaaaaaaaaaaaaaaaaaaaaa")] // 31 letters
    public async Task PostPersonalise_InvalidName_ShowsFriendlyErrorWithStatus200(string? name)
    {
        using var host = StartHost();

        var page = await Submit(host.Client, name, Lantern.Id);

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        var error = ByTestId(page.Document, "name-error").TextContent;
        Assert.Matches("(?i)name", error);
        Assert.DoesNotMatch("(?i)exception|stack", error);
        ByTestId(page.Document, "personalise-form");
        AssertAbsent(page.Document, "preview");
        Assert.DoesNotContain("<script>alert(1)", page.Raw, StringComparison.OrdinalIgnoreCase);
    }

    // T10
    [Theory]
    [InlineData(Name)]
    [InlineData("Zyxqora123")] // refused, but may be shown again
    public async Task PostPersonalise_ResponseForName_IsNotStored(string name)
    {
        using var host = StartHost();

        var page = await Submit(host.Client, name, Lantern.Id);

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.True(page.Response.Headers.CacheControl?.NoStore, "Cache-Control: no-store is missing.");
    }

    // T11
    [Fact]
    public async Task PostPersonalise_ValidName_IsNotPutInRedirectCookieOrUrl()
    {
        using var host = StartHost();
        using var client = host.CreateNoRedirectClient().UseEnglish();

        var page = AssertPreview(await Submit(client, Name, Lantern.Id));

        Assert.Null(page.Response.Headers.Location);
        Assert.False(page.Response.Headers.Contains("Refresh"));
        var cookies = page.Response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToArray() : [];
        // Anything but the antiforgery cookie could carry the name in an encoded form.
        Assert.All(cookies, c => Assert.StartsWith(".AspNetCore.Antiforgery", c));
        Assert.DoesNotContain(cookies, c => c.Contains(Name, StringComparison.OrdinalIgnoreCase));
        var urls = page.Document.All
            .SelectMany(e => e.Attributes)
            .Where(a => a.Name is "href" or "src" or "action" or "formaction")
            .Select(a => a.Value);
        Assert.DoesNotContain(urls, u => u.Contains(Name, StringComparison.OrdinalIgnoreCase));
        Assert.All(page.Document.QuerySelectorAll("form"),
            f => Assert.Equal("post", f.GetAttribute("method"), ignoreCase: true));
    }

    // T12: a name placed in the address by hand is never picked up.
    [Fact]
    public async Task GetPersonalise_NameInQueryString_IsIgnored()
    {
        using var host = StartHost();
        var form = await GetForm(host.Client);
        var query = await new FormUrlEncodedContent(
            Fields(form.Document, Name, Lantern.Id).Where(f => !f.Key.StartsWith("__"))).ReadAsStringAsync();

        var page = await GetForm(host.Client, $"{Url}?{query}");

        AssertAbsent(page.Document, "preview");
        Assert.DoesNotContain(Name, page.Raw, StringComparison.OrdinalIgnoreCase);
    }

    private static string Dump(LogEvent e) => string.Join(" | ",
        new[] { e.MessageTemplate.Text, e.RenderMessage(), e.Exception?.ToString() ?? "" }
            .Concat(e.Properties.Select(p => $"{p.Key}={p.Value}")));

    private static void AssertNameNotLogged(WebTestHost host)
    {
        // Probe: proves the sink is wired, so finding no name means something.
        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Probe").LogWarning("probe-warning");
        var events = host.Sink.Events;
        Assert.Single(events, e => e.MessageTemplate.Text == "probe-warning");
        Assert.DoesNotContain(events, e => Dump(e).Contains(Name, StringComparison.OrdinalIgnoreCase));
    }

    // T13
    [Theory]
    [InlineData("Low", Name, "preschool/lantern")]
    [InlineData("Normal", Name, "preschool/lantern")]
    [InlineData("Debug", Name, "preschool/lantern")]
    [InlineData("Low", "Zyxqora123", "preschool/lantern")]
    [InlineData("Normal", "Zyxqora123", "preschool/lantern")]
    [InlineData("Debug", "Zyxqora123", "preschool/lantern")]
    [InlineData("Low", Name, "preschool/nope")]
    [InlineData("Normal", Name, "preschool/nope")]
    [InlineData("Debug", Name, "preschool/nope")]
    public async Task PostPersonalise_AnyModeAndOutcome_NeverLogsName(string mode, string name, string storyId)
    {
        using var host = StartHost(mode);

        var page = await Submit(host.Client, name, storyId);

        // The request must have been handled, or an empty log would prove nothing.
        var outcome = storyId != Lantern.Id ? "story-not-found" : name == Name ? "preview" : "name-error";
        ByTestId(page.Document, outcome);
        AssertNameNotLogged(host);
    }

    // T14
    [Theory]
    [InlineData("Low")]
    [InlineData("Normal")]
    [InlineData("Debug")]
    public async Task PostPersonalise_WithoutAntiforgeryToken_IsRefusedAndNeverLogsName(string mode)
    {
        using var host = StartHost(mode);
        var form = await GetForm(host.Client);
        var fields = Fields(form.Document, Name, Lantern.Id).Where(f => !f.Key.StartsWith("__"));

        var page = await Read(await host.Client.PostAsync(Url, new FormUrlEncodedContent(fields)));

        Assert.Equal(HttpStatusCode.BadRequest, page.Response.StatusCode);
        Assert.DoesNotContain(Name, page.Raw, StringComparison.OrdinalIgnoreCase);
        AssertNameNotLogged(host);
    }

    // T15
    [Theory]
    [InlineData("preschool/nope")]
    [InlineData("preschool/hen")] // exists, but is not a template
    [InlineData("../secret")]
    public async Task PostPersonalise_UnknownOrNonTemplateStory_ShowsFriendlyNotFound(string storyId)
    {
        using var host = StartHost();

        var page = await Submit(host.Client, Name, storyId);

        Assert.Equal(HttpStatusCode.NotFound, page.Response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(ByTestId(page.Document, "story-not-found").TextContent));
        AssertAbsent(page.Document, "preview");
        Assert.DoesNotContain("hen found some wheat", page.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.True(page.Response.Headers.CacheControl?.NoStore, "Cache-Control: no-store is missing.");
    }
}

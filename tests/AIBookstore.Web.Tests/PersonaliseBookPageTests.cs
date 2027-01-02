using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace AIBookstore.Web.Tests;

/// <summary>
/// #68 S5: POST /personalise/book shows a template as a book with the child's name.
/// Contract: the /personalise result holds a POST form "personalise-book-form" to /personalise/book with
/// hidden storyId, wording and childName. The book page uses "ol.book > li.sheet"; errors use the same
/// test ids as /personalise: "name-error", "story-not-found", and "book-unavailable" from S3.
/// The name is never in a URL, cookie, data- attribute, log or cache.
/// </summary>
public class PersonaliseBookPageTests
{
    private const string Url = "/personalise/book";
    private const string Name = "Zyxqora";
    private const string StoryMarker = "glimmerstone";

    // Long enough for a book (40 words), with the name, a wording choice and a marker word.
    private static readonly string Body =
        "{name} found a " + StoryMarker + ". {He is|She is|They are} brave.\n\n" + StoreTestSite.Body(14, 35);

    private static string AddLantern(StoreTestSite site) =>
        site.AddTemplate("preschool", "lantern", "{name} and the Lantern", body: Body);

    private sealed record Page(HttpResponseMessage Response, string Raw, IHtmlDocument Document);

    private static async Task<Page> Read(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        return new Page(response, raw, new HtmlParser().ParseDocument(raw));
    }

    private static async Task<string> Token(HttpClient client)
    {
        var form = await Read(await client.GetAsync("/personalise"));
        return form.Document.QuerySelector("input[name='__RequestVerificationToken']")!.GetAttribute("value")!;
    }

    private static Dictionary<string, string> Fields(string storyId, string? name, string wording = "girl")
    {
        var fields = new Dictionary<string, string> { ["storyId"] = storyId, ["wording"] = wording };
        if (name is not null) fields["childName"] = name;
        return fields;
    }

    private static async Task<Page> Post(
        HttpClient client, Dictionary<string, string> fields, string url = Url, bool antiforgery = true)
    {
        var sent = new Dictionary<string, string>(fields);
        if (antiforgery) sent["__RequestVerificationToken"] = await Token(client);
        return await Read(await client.PostAsync(url, new FormUrlEncodedContent(sent)));
    }

    private static IElement[] Sheets(IHtmlDocument document) =>
        document.QuerySelectorAll("ol.book > li.sheet").ToArray();

    private static string BookText(IHtmlDocument document) => Regex.Replace(
        string.Join(' ', document.QuerySelectorAll("ol.book > li.sheet p").Select(p => p.TextContent)), @"\s+", " ");

    private static string[] Cookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToArray() : [];

    // S5 contract for the way in: the preview offers the book, and carries the choices in the body only.
    [Fact]
    public async Task Personalise_Preview_OffersBookFormWithHiddenFields()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);

        var preview = await Post(host.Client, Fields(id, Name), "/personalise");

        var form = preview.Document.ById("personalise-book-form");
        Assert.Equal("form", form.LocalName);
        Assert.Equal("post", form.GetAttribute("method"), ignoreCase: true);
        Assert.Equal(Url, form.GetAttribute("action"));
        var hidden = form.QuerySelectorAll("input[type='hidden']")
            .ToDictionary(i => i.GetAttribute("name")!, i => i.GetAttribute("value"));
        Assert.Equal(id, hidden["storyId"]);
        Assert.Equal("girl", hidden["wording"]);
        Assert.Equal(Name, hidden["childName"]);
        Assert.NotEmpty(hidden["__RequestVerificationToken"]!);
        Assert.NotEmpty(form.QuerySelector("button[type='submit'], button:not([type])")!.TextContent.Trim());
    }

    // T27
    [Fact]
    public async Task PersonaliseBook_ValidPost_ShowsNameOnSheetsWithNoStore()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);
        var sample = await host.Page($"/stories/{id}/book");

        var page = await Post(host.Client, Fields(id, Name));

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.True(page.Response.Headers.CacheControl?.NoStore, "Cache-Control: no-store is missing.");
        var sheets = Sheets(page.Document);
        // Same size and sides for every child (design D3).
        Assert.NotEmpty(Sheets(sample));
        Assert.Equal(
            Sheets(sample).Select(s => s.GetAttribute("data-side")),
            sheets.Select(s => s.GetAttribute("data-side")));
        Assert.Contains($"{Name} and the Lantern", sheets[0].TextContent);
        Assert.Contains($"{Name} found a {StoryMarker}.", BookText(page.Document));
        Assert.Contains("She is brave.", BookText(page.Document));
        Assert.DoesNotContain("{", string.Concat(sheets.Select(s => s.TextContent)));
        Assert.NotNull(page.Document.QuerySelector("link[rel=stylesheet][href^='/css/book.css']"));
        Assert.NotNull(page.Document.QuerySelector("script[src^='/js/book.js']"));
    }

    // #81: the title ends up in the tab and in browser history.
    [Fact]
    public async Task PersonaliseBook_ValidPost_LeavesNameOutOfPageTitle()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);

        var page = await Post(host.Client, Fields(id, Name));

        Assert.Contains($"{Name} and the Lantern", Sheets(page.Document)[0].TextContent);
        Assert.DoesNotContain(Name, page.Document.Title, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("Your book - ", page.Document.Title);
    }

    // #81: the preview is the other page that shows the name.
    [Fact]
    public async Task Personalise_Preview_LeavesNameOutOfPageTitle()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);

        var preview = await Post(host.Client, Fields(id, Name), "/personalise");

        Assert.Contains(Name, preview.Document.ById("preview-title").TextContent);
        Assert.DoesNotContain(Name, preview.Document.Title, StringComparison.OrdinalIgnoreCase);
    }

    // T28
    [Fact]
    public async Task PersonaliseBook_MissingAntiforgery_IsRejected()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open();

        var page = await Post(host.Client, Fields(id, Name), antiforgery: false);

        Assert.Equal(HttpStatusCode.BadRequest, page.Response.StatusCode);
        Assert.DoesNotContain(Name, page.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(StoryMarker, page.Raw);
    }

    // T29
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("Zyxqora<script>alert(1)</script>")]
    [InlineData("Zyxqoraaaaaaaaaaaaaaaaaaaaaaaaa")] // 31 letters
    public async Task PersonaliseBook_InvalidName_ShowsErrorAndNoBook(string? name)
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);

        var page = await Post(host.Client, Fields(id, name));

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.NotEmpty(page.Document.ById("name-error").Text());
        Assert.Empty(Sheets(page.Document));
        Assert.DoesNotContain(StoryMarker, page.Raw);
        Assert.DoesNotContain("<script>alert(1)", page.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.True(page.Response.Headers.CacheControl?.NoStore, "Cache-Control: no-store is missing.");
    }

    // T29: the name is read from the body only.
    [Fact]
    public async Task PersonaliseBook_NameOnlyInQueryString_IsIgnored()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);

        var page = await Post(host.Client, Fields(id, name: null), $"{Url}?childName={Name}");

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.NotEmpty(page.Document.ById("name-error").Text());
        Assert.Empty(Sheets(page.Document));
        Assert.DoesNotContain(Name, page.Raw, StringComparison.OrdinalIgnoreCase);
    }

    // T30
    [Theory]
    [InlineData("preschool/nope", "templates", "Development")]
    [InlineData("preschool/hen", "templates", "Development")] // listed, but not a template
    [InlineData("../secret", "templates", "Development")]
    [InlineData("preschool/lantern", "templates-draft", "Production")] // unapproved, so not listed
    public async Task PersonaliseBook_NonTemplateOrUnlistedId_ReturnsNotFound(
        string storyId, string folder, string environment)
    {
        using var site = new StoreTestSite { TemplateFolder = folder };
        AddLantern(site);
        site.Add("preschool", "hen", "The Hen", body: "The hen found a " + StoryMarker + ". " + StoreTestSite.Body(14, 35));
        var host = site.Open(english: true, environment: environment);

        var page = await Post(host.Client, Fields(storyId, Name));

        Assert.Equal(HttpStatusCode.NotFound, page.Response.StatusCode);
        Assert.NotEmpty(page.Document.ById("story-not-found").Text());
        Assert.Empty(Sheets(page.Document));
        Assert.DoesNotContain(StoryMarker, page.Raw);
        Assert.True(page.Response.Headers.CacheControl?.NoStore, "Cache-Control: no-store is missing.");
    }

    // Design 4.1: no fitting size gives an explanation and no partial book, status 200.
    [Fact]
    public async Task PersonaliseBook_NoFittingSize_ShowsMessageAndNoSheets()
    {
        using var site = new StoreTestSite();
        var id = site.AddTemplate("preschool", "long", "Long", body: "{name} ran.\n\n" + StoreTestSite.Body(200, 100));
        var host = site.Open(english: true);

        var page = await Post(host.Client, Fields(id, Name));

        Assert.Equal(HttpStatusCode.OK, page.Response.StatusCode);
        Assert.NotEmpty(page.Document.ById("book-unavailable").Text());
        Assert.Empty(Sheets(page.Document));
        Assert.True(page.Response.Headers.CacheControl?.NoStore, "Cache-Control: no-store is missing.");
    }

    // T31
    [Fact]
    public async Task PersonaliseBook_Response_HasNameInNoUrlCookieOrDataAttribute()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);
        using var client = host.CreateNoRedirectClient().UseEnglish();

        var page = await Post(client, Fields(id, Name));

        // Without a book the checks below would prove nothing.
        Assert.Contains($"{Name} found a {StoryMarker}.", BookText(page.Document));
        Assert.Null(page.Response.Headers.Location);
        Assert.False(page.Response.Headers.Contains("Refresh"));
        Assert.All(Cookies(page.Response), c => Assert.StartsWith(".AspNetCore.Antiforgery", c));
        Assert.DoesNotContain(
            page.Response.Headers.Concat(page.Response.Content.Headers).SelectMany(h => h.Value),
            v => v.Contains(Name, StringComparison.OrdinalIgnoreCase));
        // The only attribute that may carry the name is the value of a hidden childName field in a POST body.
        var carriers = page.Document.All
            .SelectMany(e => e.Attributes.Select(a => (Element: e, Attribute: a)))
            .Where(x => x.Attribute.Value.Contains(Name, StringComparison.OrdinalIgnoreCase));
        Assert.All(carriers, x =>
        {
            Assert.Equal("value", x.Attribute.Name);
            Assert.Equal("childName", x.Element.GetAttribute("name"));
            Assert.Equal("hidden", x.Element.GetAttribute("type"));
            Assert.Equal("post", x.Element.Closest("form")?.GetAttribute("method"), ignoreCase: true);
        });
        Assert.All(page.Document.QuerySelectorAll("script"), s => Assert.Empty(s.TextContent.Trim()));
    }

    // T31, cache: nothing of one child's book may turn up in a later response.
    [Fact]
    public async Task PersonaliseBook_LaterRequests_DoNotContainTheEarlierName()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true);

        var first = await Post(host.Client, Fields(id, Name));
        var second = await Post(host.Client, Fields(id, "Mirela"));
        var library = await Read(await host.Client.GetAsync($"/stories/{id}/book"));
        var address = await Read(await host.Client.GetAsync($"{Url}?storyId={id}&childName={Name}"));

        Assert.Contains($"{Name} found a {StoryMarker}.", BookText(first.Document));
        Assert.Contains($"Mirela found a {StoryMarker}.", BookText(second.Document));
        Assert.All(new[] { second, library, address },
            p => Assert.DoesNotContain(Name, p.Raw, StringComparison.OrdinalIgnoreCase));
    }

    private static string Dump(LogEvent e) => string.Join(" | ",
        new[] { e.MessageTemplate.Text, e.RenderMessage(), e.Exception?.ToString() ?? "" }
            .Concat(e.Properties.Select(p => $"{p.Key}={p.Value}")));

    // T32
    [Fact]
    public async Task PersonaliseBook_DebugLogging_LogsNeitherNameNorStoryText()
    {
        using var site = new StoreTestSite();
        var id = AddLantern(site);
        var host = site.Open(english: true, mode: "Debug");

        var book = await Post(host.Client, Fields(id, Name));
        var badName = await Post(host.Client, Fields(id, Name + "123"));
        var unknown = await Post(host.Client, Fields("preschool/nope", Name));
        var forged = await Post(host.Client, Fields(id, Name), antiforgery: false);

        // Every outcome must have been handled by the book route, or a quiet log would prove nothing.
        Assert.Contains($"{Name} found a {StoryMarker}.", BookText(book.Document));
        Assert.NotEmpty(badName.Document.ById("name-error").Text());
        Assert.NotEmpty(unknown.Document.ById("story-not-found").Text());
        Assert.Equal(HttpStatusCode.BadRequest, forged.Response.StatusCode);

        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Probe").LogWarning("probe-warning");
        var events = host.Sink.Events;
        Assert.Single(events, e => e.MessageTemplate.Text == "probe-warning");
        Assert.DoesNotContain(events, e => Dump(e).Contains(Name, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(events, e => Dump(e).Contains(StoryMarker, StringComparison.OrdinalIgnoreCase));
    }
}

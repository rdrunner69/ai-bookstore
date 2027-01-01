using System.Net;
using AIBookstore.Application.Stories;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Web.Tests;

/// <summary>
/// Store v2 slice S1 (#46): German first, English switchable. Test numbers are the S1 numbers
/// in docs/store-v2-design.md. Story titles and story text are content and are not translated.
/// </summary>
public class LocalisationTests
{
    private const string Origin = "https://books.example";
    private const string Secret = "SECRETFAILURE5d1e";

    private static readonly StoryInfo Lantern = new("preschool/lantern", "{name} and the Little Lantern", "preschool", true);
    private static readonly StoryInfo Draft = new("preschool/draft", "{name} and the Moon", "preschool", true) { IsDraft = true };
    private static readonly StoryInfo Hen = new("preschool/hen", "The Little Red Hen", "preschool", false);

    private sealed record Page(HttpResponseMessage Response, IHtmlDocument Document)
    {
        public HttpStatusCode Status => Response.StatusCode;
        public string Lang => Document.DocumentElement.GetAttribute("lang") ?? "";
    }

    private static WebTestHost StartHost(Action<IWebHostBuilder>? configure = null)
    {
        var catalog = new FakeStoryCatalog(Lantern, Draft, Hen);
        const string text = "TITLE: {name} and the Little Lantern\nAGE: preschool\nKIND: template\n---\n" +
                            "{name} found a lantern in the snow.\n";
        catalog.Texts[Lantern.Id] = text;
        catalog.Texts[Draft.Id] = text;
        return WebTestHost.Start("Normal", b =>
        {
            b.ConfigureTestServices(s => s.AddSingleton<IStoryCatalog>(catalog));
            configure?.Invoke(b);
        });
    }

    private static HttpClient Client(WebTestHost host, string language)
    {
        var client = host.CreateNoRedirectClient();
        return language == "en" ? client.UseEnglish() : client;
    }

    private static async Task<Page> Read(HttpResponseMessage response) =>
        new(response, new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync()));

    private static async Task<Page> Get(HttpClient client, string url) => await Read(await client.GetAsync(url));

    private static IElement ByTestId(IParentNode parent, string testId) =>
        Assert.Single(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    private static string Text(INode node) => string.Join(" ",
        node.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static async Task<Page> Personalise(HttpClient client, string name, string storyId)
    {
        var form = ByTestId((await Get(client, "/personalise")).Document, "personalise-form");
        var fields = form.QuerySelectorAll("input[type='hidden']")
            .ToDictionary(i => i.GetAttribute("name")!, i => i.GetAttribute("value")!);
        fields["childName"] = name;
        fields["wording"] = "neutral";
        fields["storyId"] = storyId;
        return await Read(await client.PostAsync("/personalise", new FormUrlEncodedContent(fields)));
    }

    // S1 T1
    [Theory]
    [InlineData(null, "/")]
    [InlineData("en", "/")]
    [InlineData("en-US,en;q=0.9", "/stories")]
    [InlineData("en-US,en;q=0.9", "/personalise")]
    [InlineData(null, "/?culture=en&ui-culture=en")]
    public async Task Get_WithoutCultureCookie_IsGermanWhateverTheRequestAsksFor(string? acceptLanguage, string url)
    {
        using var host = StartHost();
        if (acceptLanguage is not null) host.Client.DefaultRequestHeaders.Add("Accept-Language", acceptLanguage);

        var page = await Get(host.Client, url);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.StartsWith("de", page.Lang);
    }

    // S1 T1: real German wording, including labels that come from C# and not from a view.
    [Theory]
    [InlineData("/", "[data-testid='landing-headline']", "(?i)buch|bücher|geschichte")]
    [InlineData("/", "[data-testid='privacy-note']", "(?i)kind")]
    [InlineData("/stories", "[data-testid='age-review-notice']", "(?i)alter")]
    [InlineData("/stories", "option[value='preschool']", "(?i)vorschul")]
    [InlineData("/stories", "option[value='class1-4']", "(?i)klasse")]
    [InlineData("/stories", "[data-testid='story-item'] .tag", "(?i)vorschul")]
    [InlineData("/stories?ageGroup=grown-ups", "[data-testid='story-empty']", "(?i)geschichte")]
    [InlineData("/personalise", "h1", "(?i)geschichte")]
    [InlineData("/personalise", "option[value='preschool/draft']", "(?i)entwurf")]
    public async Task Get_WithoutCultureCookie_ShowsGermanWording(string url, string selector, string pattern)
    {
        using var host = StartHost();

        var page = await Get(host.Client, url);

        var element = page.Document.QuerySelector(selector);
        Assert.NotNull(element);
        Assert.Matches(pattern, Text(element));
    }

    // S1 T1: the cookie wins over Accept-Language.
    [Theory]
    [InlineData("/")]
    [InlineData("/stories")]
    [InlineData("/personalise")]
    public async Task Get_EnglishCookieAndGermanAcceptLanguage_IsEnglish(string url)
    {
        using var host = StartHost();
        var client = Client(host, "en");
        client.DefaultRequestHeaders.Add("Accept-Language", "de-DE");

        var page = await Get(client, url);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.StartsWith("en", page.Lang);
    }

    // S1 T1: page chrome, titles and accessible names are translated too.
    [Theory]
    [InlineData("/", "title")]
    [InlineData("/stories", "title")]
    [InlineData("/personalise", "title")]
    [InlineData("/", ".skip")]
    [InlineData("/", ".banner")]
    [InlineData("/", "footer")]
    [InlineData("/", "header nav a[href='/']")]
    [InlineData("/", "header nav a[href='/stories']")]
    [InlineData("/", "header nav")]
    [InlineData("/", "header nav", "aria-label")]
    [InlineData("/", "svg[role='img']", "aria-label")]
    [InlineData("/personalise", "legend")]
    public async Task Get_GermanAndEnglish_ShowDifferentWording(string url, string selector, string? attribute = null)
    {
        using var host = StartHost();

        var german = (await Get(Client(host, "de"), url)).Document.QuerySelector(selector);
        var english = (await Get(Client(host, "en"), url)).Document.QuerySelector(selector);

        Assert.NotNull(german);
        Assert.NotNull(english);
        string Value(IElement e) => attribute is null ? Text(e) : e.GetAttribute(attribute) ?? "";
        Assert.NotEqual("", Value(german));
        Assert.NotEqual(Value(english), Value(german));
    }

    // S1: story titles and story text are content and stay as written.
    [Fact]
    public async Task PostPersonalise_German_KeepsStoryContentUntranslated()
    {
        using var host = StartHost();
        var client = Client(host, "de");

        var library = await Get(client, "/stories");
        var preview = await Personalise(client, "Zyxqora", Lantern.Id);

        Assert.StartsWith("de", preview.Lang);
        Assert.Contains(Hen.Title,
            library.Document.QuerySelectorAll("[data-testid='story-title']").Select(Text));
        Assert.Equal("Zyxqora and the Little Lantern", Text(ByTestId(preview.Document, "preview-title")));
        Assert.Equal("Zyxqora found a lantern in the snow.",
            Text(ByTestId(preview.Document, "preview-page")));
    }

    // S1 T3: validation text.
    [Theory]
    [InlineData("de", "(?i)buchstaben")]
    [InlineData("en", "(?i)letters")]
    public async Task PostPersonalise_InvalidName_ExplainsInTheChosenLanguage(string language, string pattern)
    {
        using var host = StartHost();

        var page = await Personalise(Client(host, language), "123", Lantern.Id);

        Assert.StartsWith(language, page.Lang);
        Assert.Matches(pattern, Text(ByTestId(page.Document, "name-error")));
    }

    // S1 T3: unknown story.
    [Theory]
    [InlineData("de", "(?i)geschichte")]
    [InlineData("en", "(?i)story")]
    public async Task PostPersonalise_UnknownStory_ExplainsInTheChosenLanguage(string language, string pattern)
    {
        using var host = StartHost();

        var page = await Personalise(Client(host, language), "Zyxqora", "preschool/nope");

        Assert.Equal(HttpStatusCode.NotFound, page.Status);
        Assert.StartsWith(language, page.Lang);
        Assert.Matches(pattern, Text(ByTestId(page.Document, "story-not-found")));
    }

    // S1 T3: unknown address.
    [Theory]
    [InlineData("de", "(?i)seite")]
    [InlineData("en", "(?i)page")]
    public async Task Get_UnknownAddress_Shows404PageInTheChosenLanguage(string language, string pattern)
    {
        using var host = StartHost();

        var page = await Get(Client(host, language), "/no-such-page");

        Assert.Equal(HttpStatusCode.NotFound, page.Status);
        var error = ByTestId(page.Document, "error-page");
        Assert.StartsWith(language, page.Lang);
        Assert.Matches(pattern, Text(ByTestId(error, "error-message")));
    }

    // S1 T3: server failure, outside Development. The exception message is never shown.
    [Theory]
    [InlineData("de", "(?i)fehler|schiefgelaufen")]
    [InlineData("en", "(?i)error|wrong")]
    public async Task Get_ServerFailure_ShowsErrorPageInTheChosenLanguage(string language, string pattern)
    {
        using var host = WebTestHost.Start("Normal", b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("https_port", "443");
            b.ConfigureTestServices(s => s.AddSingleton<IStoryCatalog>(new ThrowingCatalog()));
        });
        var client = host.CreateClientFor(Origin);
        if (language == "en") client.UseEnglish();
        HttpResponseMessage? response = null;

        var escaped = await Record.ExceptionAsync(async () => response = await client.GetAsync("/stories"));

        Assert.True(escaped is null, $"No error page: {escaped?.GetType().Name} left the application.");
        var page = await Read(response!);
        Assert.Equal(HttpStatusCode.InternalServerError, page.Status);
        var error = ByTestId(page.Document, "error-page");
        Assert.StartsWith(language, page.Lang);
        Assert.Matches(pattern, Text(ByTestId(error, "error-message")));
        Assert.DoesNotContain(Secret, page.Document.DocumentElement.OuterHtml);
    }

    private sealed class ThrowingCatalog : IStoryCatalog
    {
        public Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default) =>
            throw new InvalidOperationException(Secret);

        public Task<string?> ReadAsync(string storyId, CancellationToken ct = default) =>
            throw new InvalidOperationException(Secret);
    }
}

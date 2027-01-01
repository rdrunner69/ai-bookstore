using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AIBookstore.Web.Tests;

/// <summary>
/// S1 T2 (#46): POST /culture, driven through the form on the page. data-testids: culture-form
/// with submit buttons culture-de and culture-en (name "culture") and a hidden returnUrl.
/// </summary>
public class CultureSwitchTests
{
    private const string Library = "/stories?ageGroup=preschool";

    private static WebTestHost StartHost() => WebTestHost.Start("Normal");

    private static async Task<IHtmlDocument> Get(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    private static IElement ByTestId(IParentNode parent, string testId) =>
        Assert.Single(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    /// <summary>The fields a browser sends when the given language button is pressed.</summary>
    private static async Task<Dictionary<string, string>> Fields(HttpClient client, string url, string language)
    {
        var form = ByTestId(await Get(client, url), "culture-form");
        var fields = form.QuerySelectorAll("input[type='hidden']")
            .ToDictionary(i => i.GetAttribute("name")!, i => i.GetAttribute("value") ?? "");
        var button = ByTestId(form, $"culture-{language}");
        fields[button.GetAttribute("name")!] = button.GetAttribute("value")!;
        return fields;
    }

    private static Task<HttpResponseMessage> Post(HttpClient client, Dictionary<string, string> fields) =>
        client.PostAsync("/culture", new FormUrlEncodedContent(fields));

    private static string[] SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToArray() : [];

    private static string[] CultureCookies(HttpResponseMessage response) =>
        SetCookies(response).Where(c => c.StartsWith(TestCulture.CookieName + "=")).ToArray();

    private static string CookieValue(string setCookie) =>
        Uri.UnescapeDataString(setCookie.Split(';')[0][(TestCulture.CookieName.Length + 1)..]);

    // S1 T2
    [Theory]
    [InlineData("/")]
    [InlineData(Library)]
    [InlineData("/personalise")]
    public async Task GetPage_Any_OffersLanguageFormWithAntiforgeryAndLocalReturnUrl(string url)
    {
        using var host = StartHost();

        var document = await Get(host.Client, url);

        var form = ByTestId(document, "culture-form");
        Assert.Equal("post", form.GetAttribute("method"), ignoreCase: true);
        Assert.Equal("/culture", form.GetAttribute("action"));
        Assert.Single(form.QuerySelectorAll("input[type='hidden'][name='__RequestVerificationToken']"));
        var returnUrl = Assert.Single(form.QuerySelectorAll("input[type='hidden'][name='returnUrl']"));
        Assert.Equal(url, returnUrl.GetAttribute("value"));
        Assert.Equal("culture", ByTestId(form, "culture-de").GetAttribute("name"));
        Assert.Equal("culture", ByTestId(form, "culture-en").GetAttribute("name"));
    }

    // S1 T2
    [Fact]
    public async Task PostCulture_English_SetsCultureOnlyCookieAndReturnsToThePage()
    {
        using var host = StartHost();
        using var client = host.CreateNoRedirectClient();

        var response = await Post(client, await Fields(client, Library, "en"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Library, response.Headers.Location?.OriginalString);
        var cookie = Assert.Single(CultureCookies(response));
        Assert.Equal(TestCulture.English, CookieValue(cookie));
        Assert.Contains("samesite=lax", cookie.Split(';', StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);
        Assert.All(SetCookies(response), c => Assert.True(
            c.StartsWith(TestCulture.CookieName + "=") || c.StartsWith(".AspNetCore.Antiforgery"), c));
        var next = await Get(client, Library);
        Assert.Equal("en", next.DocumentElement.GetAttribute("lang"));
    }

    // S1 T2
    [Fact]
    public async Task PostCulture_GermanAfterEnglish_SwitchesBack()
    {
        using var host = StartHost();
        using var client = host.CreateNoRedirectClient();
        await Post(client, await Fields(client, "/", "en"));

        var response = await Post(client, await Fields(client, "/", "de"));

        Assert.Equal(TestCulture.German, CookieValue(Assert.Single(CultureCookies(response))));
        var next = await Get(client, "/");
        Assert.StartsWith("de", next.DocumentElement.GetAttribute("lang"));
    }

    // S1 T2
    [Fact]
    public async Task PostCulture_WithoutAntiforgeryToken_IsRefusedAndSetsNoCookie()
    {
        using var host = StartHost();
        using var client = host.CreateNoRedirectClient();

        var response = await Post(client, new() { ["culture"] = "en", ["returnUrl"] = "/" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(CultureCookies(response));
    }

    // S1 T2: refused means 400, or a redirect that stays on this site.
    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("http://evil.example/stories")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example/")]
    [InlineData("javascript:alert(1)")]
    public async Task PostCulture_ExternalReturnUrl_IsNeverFollowed(string returnUrl)
    {
        using var host = StartHost();
        using var client = host.CreateNoRedirectClient();
        var fields = await Fields(client, "/", "en");
        fields["returnUrl"] = returnUrl;

        var response = await Post(client, fields);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.BadRequest });
        if (response.StatusCode == HttpStatusCode.Redirect)
        {
            var location = response.Headers.Location?.OriginalString ?? "";
            Assert.Matches(@"^/($|[^/\\])", location);
            Assert.DoesNotContain("evil.example", location);
        }
    }

    // S1 T2: only the two offered cultures ever reach the cookie.
    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en|uic=en;x=1")]
    [InlineData("")]
    public async Task PostCulture_UnsupportedCulture_IsNotStored(string culture)
    {
        using var host = StartHost();
        using var client = host.CreateNoRedirectClient();
        var fields = await Fields(client, "/", "en");
        fields["culture"] = culture;

        var response = await Post(client, fields);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.BadRequest });
        Assert.All(CultureCookies(response), c => Assert.Equal(TestCulture.German, CookieValue(c)));
    }
}

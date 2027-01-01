using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AIBookstore.Web.Tests;

/// <summary>
/// Review findings #30, run against the application's own catalog registration with story
/// folders in a temp directory.
/// </summary>
public sealed class ReviewFindingsTests : IDisposable
{
    private const string Origin = "https://books.example";
    private const string DraftMark = "(draft story, not approved)";

    private readonly string _temp = Directory.CreateTempSubdirectory("aibookstore-review-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private string Folder(string relative) => Directory.CreateDirectory(Path.Combine(_temp, relative)).FullName;

    private void Write(string relative, string title, string artLine = "[art: a lantern]")
    {
        var path = Path.Combine(_temp, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path,
            $"TITLE: {{name}} and the {title}\nAGE: preschool\nKIND: template\n---\n" +
            $"{artLine}\n\n{{name}} found a {title}.\n");
    }

    /// <summary>
    /// docs holds one approved story and two drafts; approved holds one approved story.
    /// The setting under test gets the given folder, the other setting gets the approved folder.
    /// </summary>
    private WebTestHost StartDraftHost(string environment, string setting, string configured)
    {
        Write("approved/approved-tale.txt", "Lighthouse");
        Write("docs/kite-day.txt", "Kite");
        Write("docs/templates-draft/secret-draft.txt", "Moonpetal");
        Write("docs/templates-draft/nested/deeper-draft.txt", "Deepwell");
        var other = setting == "Stories:TemplatePath" ? "Stories:LibraryPath" : "Stories:TemplatePath";

        var host = WebTestHost.Start("Normal", b =>
        {
            b.UseEnvironment(environment);
            b.UseSetting(setting, Folder(configured));
            b.UseSetting(other, Folder("approved"));
        });
        // The draft labels asserted below are the English ones.
        host.Client.UseEnglish();
        return host;
    }

    private static async Task<(HttpStatusCode Status, string Raw, IHtmlDocument Document)> Read(
        HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, raw, new HtmlParser().ParseDocument(raw));
    }

    private static IElement ByTestId(IParentNode parent, string testId) =>
        Assert.Single(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    private static IElement[] Options(IHtmlDocument document) =>
        ByTestId(document, "story-select").QuerySelectorAll("option").ToArray();

    private static string[] OptionValues(IHtmlDocument document) =>
        Options(document).Select(o => o.GetAttribute("value")!).Order(StringComparer.Ordinal).ToArray();

    private static async Task<(HttpStatusCode Status, string Raw, IHtmlDocument Document)> Submit(
        HttpClient client, IHtmlDocument form, string storyId)
    {
        var fields = ByTestId(form, "personalise-form").QuerySelectorAll("input[type='hidden']")
            .ToDictionary(i => i.GetAttribute("name")!, i => i.GetAttribute("value")!);
        fields["childName"] = "Zyxqora";
        fields["wording"] = "neutral";
        fields["storyId"] = storyId;
        return await Read(await client.PostAsync("/personalise", new FormUrlEncodedContent(fields)));
    }

    // #30 T1: a story in or under templates-draft is never served outside Development.
    [Theory]
    [InlineData("Production", "Stories:TemplatePath", "docs/templates-draft")]
    [InlineData("Production", "Stories:TemplatePath", "docs")]
    [InlineData("Production", "Stories:TemplatePath", "docs/templates-draft/nested")]
    [InlineData("Production", "Stories:LibraryPath", "docs/templates-draft")]
    [InlineData("Production", "Stories:LibraryPath", "docs")]
    [InlineData("Production", "Stories:LibraryPath", "docs/templates-draft/nested")]
    [InlineData("Staging", "Stories:TemplatePath", "docs")]
    [InlineData("Staging", "Stories:LibraryPath", "docs/templates-draft")]
    public async Task DraftStory_OutsideDevelopment_IsNeverServed(string environment, string setting, string configured)
    {
        using var host = StartDraftHost(environment, setting, configured);
        using var client = host.CreateClientFor(Origin).UseEnglish();
        Assert.Equal(environment, host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        string[] approved = configured == "docs" ? ["approved-tale", "kite-day"] : ["approved-tale"];

        var library = await Read(await client.GetAsync("/stories"));
        var form = await Read(await client.GetAsync("/personalise"));

        Assert.Equal(HttpStatusCode.OK, library.Status);
        Assert.Equal(HttpStatusCode.OK, form.Status);
        Assert.DoesNotContain("Moonpetal", library.Raw);
        Assert.DoesNotContain("Deepwell", library.Raw);
        Assert.DoesNotContain("Moonpetal", form.Raw);
        Assert.DoesNotContain("Deepwell", form.Raw);
        // Approved stories are still served, so dropping every story does not pass.
        Assert.Equal(approved, OptionValues(form.Document));
        Assert.Equal(approved.Length, library.Document.QuerySelectorAll("[data-testid='story-item']").Length);

        foreach (var id in new[]
                 {
                     "secret-draft", "deeper-draft", "nested/deeper-draft",
                     "templates-draft/secret-draft", "templates-draft/nested/deeper-draft"
                 })
        {
            var preview = await Submit(client, form.Document, id);
            Assert.Equal(HttpStatusCode.NotFound, preview.Status);
        }
    }

    // #30 T2
    [Theory]
    [InlineData("Stories:TemplatePath", "docs/templates-draft", "secret-draft")]
    [InlineData("Stories:TemplatePath", "docs", "templates-draft/secret-draft")]
    [InlineData("Stories:LibraryPath", "docs/templates-draft", "secret-draft")]
    [InlineData("Stories:LibraryPath", "docs", "templates-draft/secret-draft")]
    public async Task DraftStory_InDevelopment_IsOfferedAndPreviewedWithDraftLabel(
        string setting, string configured, string draftId)
    {
        using var host = StartDraftHost("Development", setting, configured);

        var form = await Read(await host.Client.GetAsync("/personalise"));

        var draft = Assert.Single(Options(form.Document), o => o.GetAttribute("value") == draftId);
        Assert.Contains(DraftMark, draft.TextContent);
        var approved = Assert.Single(Options(form.Document), o => o.GetAttribute("value") == "approved-tale");
        Assert.DoesNotContain(DraftMark, approved.TextContent);

        var preview = await Submit(host.Client, form.Document, draftId);

        Assert.Equal(HttpStatusCode.OK, preview.Status);
        Assert.Equal("draft story, not approved", ByTestId(preview.Document, "draft-label").TextContent.Trim());
    }

    // #30 T4
    [Theory]
    [InlineData("[art: {name} holding a lantern]")]
    [InlineData("[art: a child with {his|her|their} lantern]")]
    public async Task TemplateWithTokenInArtLine_IsNotListedAndNeverFailsTheRequest(string artLine)
    {
        Write("library/good.txt", "Lantern");
        Write("library/bad.txt", "Broken", artLine);
        using var host = WebTestHost.Start("Normal", b =>
        {
            b.UseSetting("Stories:LibraryPath", Folder("library"));
            b.UseSetting("Stories:TemplatePath", Folder("no-templates"));
        });
        var form = await Read(await host.Client.GetAsync("/personalise"));

        var preview = await Submit(host.Client, form.Document, "bad");
        var library = await Read(await host.Client.GetAsync("/stories"));

        Assert.Equal(HttpStatusCode.NotFound, preview.Status);
        Assert.Equal(new[] { "good" }, OptionValues(form.Document));
        Assert.Single(library.Document.QuerySelectorAll("[data-testid='story-item']"));
        Assert.DoesNotContain("Broken", library.Raw);
    }
}

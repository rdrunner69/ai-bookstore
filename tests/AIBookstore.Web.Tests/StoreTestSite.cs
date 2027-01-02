using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;

namespace AIBookstore.Web.Tests;

/// <summary>
/// The real application over a temporary story library, so search and product pages are tested
/// with nothing but what a story file already holds: title, TAGS, AGE, KIND and body.
/// </summary>
public sealed class StoreTestSite : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aibookstore-store-");
    private WebTestHost? _host;

    private string Library => Path.Combine(_root.FullName, "library");

    // Change before Open to "templates-draft" to make every template unapproved.
    public string TemplateFolder { get; set; } = "templates";

    // 40 words: the shortest story a book accepts, and still one preschool reading page.
    private static readonly string DefaultBody = "Once upon a time. " + Body(1, 36);

    /// <summary>Adds a library story. The id is "age/name", as the file catalog builds it.</summary>
    public string Add(string age, string name, string title, string tags = "", string? body = null) =>
        Write(Library, age, name, $"TITLE: {title}\nTAGS: {Tags(age, tags)}\nAGE: {age}\n---\n{body ?? DefaultBody}");

    public string AddTemplate(string age, string name, string title, string tags = "", string? body = null) =>
        Write(Path.Combine(_root.FullName, TemplateFolder), age, name,
            $"TITLE: {title}\nTAGS: {Tags(age, tags)}\nAGE: {age}\nKIND: template\n---\n{body ?? "{name} went out to play.\n"}");

    public void AddVariant(string id, string title, string body, string extra = "", string language = "de") =>
        WriteVariant(Library, id, title, body, extra, language);

    public void AddTemplateVariant(string id, string title, string body) =>
        WriteVariant(Path.Combine(_root.FullName, TemplateFolder), id, title, body, "KIND: template\n", "de");

    private static void WriteVariant(string folder, string id, string title, string body, string extra, string language)
    {
        var parts = id.Split('/');
        Write(Path.Combine(folder + "-variants", language), parts[0], parts[1],
            $"TITLE: {title}\nAGE: {parts[0]}\nLANGUAGE: {language}\n{extra}---\n{body}");
    }

    /// <summary>A body of exactly paragraphs * wordsEach words.</summary>
    public static string Body(int paragraphs, int wordsEach) =>
        string.Join("\n\n", Enumerable.Repeat(string.Join(' ', Enumerable.Repeat("word", wordsEach - 1)) + " end.", paragraphs)) + "\n";

    public WebTestHost Open(bool english = false, string environment = "Development", string mode = "Normal")
    {
        Directory.CreateDirectory(Library);
        Directory.CreateDirectory(Path.Combine(_root.FullName, TemplateFolder));
        _host = WebTestHost.Start(mode, b =>
        {
            b.UseEnvironment(environment);
            b.UseSetting("Stories:LibraryPath", Library);
            b.UseSetting("Stories:TemplatePath", Path.Combine(_root.FullName, TemplateFolder));
        });
        if (environment != "Development")
        {
            _host.Client.BaseAddress = new Uri("https://localhost");
        }

        if (english) _host.Client.UseEnglish();
        return _host;
    }

    public void Dispose()
    {
        _host?.Dispose();
        _root.Delete(recursive: true);
    }

    // Like the real library: every file is tagged with its age group and public-domain.
    private static string Tags(string age, string extra) =>
        extra.Length == 0 ? $"{age},public-domain" : $"{age},public-domain,{extra}";

    private static string Write(string folder, string age, string name, string text)
    {
        var directory = Directory.CreateDirectory(Path.Combine(folder, age));
        File.WriteAllText(Path.Combine(directory.FullName, name + ".txt"), text);
        return $"{age}/{name}";
    }
}

public static class StorePages
{
    public static async Task<IHtmlDocument> ReadPage(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    public static async Task<IHtmlDocument> Page(this WebTestHost host, string url, HttpStatusCode expected = HttpStatusCode.OK) =>
        await ReadPage(await host.Client.GetAsync(url), expected);

    public static IElement ById(this IParentNode parent, string testId) =>
        Assert.Single(parent.QuerySelectorAll($"[data-testid='{testId}']"));

    public static IElement[] AllById(this IParentNode parent, string testId) =>
        parent.QuerySelectorAll($"[data-testid='{testId}']").ToArray();

    public static string Text(this IElement element) => element.TextContent.Trim();

    /// <summary>Listed titles in page order.</summary>
    public static string[] Titles(this IHtmlDocument document) =>
        document.AllById("story-item").Select(item => item.ById("story-title").Text()).ToArray();

    /// <summary>What a browser without JavaScript would send for this form.</summary>
    public static Dictionary<string, string> FormFields(IElement form)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var control in form.QuerySelectorAll("input[name], select[name]"))
        {
            var name = control.GetAttribute("name")!;
            if (control is IHtmlSelectElement select)
            {
                fields[name] = select.Value ?? string.Empty;
            }
            else if (control is IHtmlInputElement input
                     && input.Type is not ("submit" or "button")
                     && (input.Type is not ("radio" or "checkbox") || input.IsChecked))
            {
                fields[name] = input.Value;
            }
        }

        return fields;
    }

    public static IElement SearchForm(this IHtmlDocument document)
    {
        var input = document.ById("search-input");
        var form = input.Closest("form");
        Assert.NotNull(form);
        Assert.Equal("post", form!.GetAttribute("method"), ignoreCase: true);
        Assert.Equal("q", input.GetAttribute("name"));
        return form;
    }

    /// <summary>Opens the library page and submits its search form.</summary>
    public static async Task<IHtmlDocument> Search(this WebTestHost host, string query, string startUrl = "/stories")
    {
        var form = (await host.Page(startUrl)).SearchForm();
        var fields = FormFields(form);
        fields["q"] = query;
        return await ReadPage(await host.Client.PostAsync(
            form.GetAttribute("action") ?? "/stories", new FormUrlEncodedContent(fields)));
    }

    /// <summary>Follows "pager-next": a link, or a submit button of a POST form for searches.</summary>
    public static async Task<IHtmlDocument> Next(this WebTestHost host, IElement next)
    {
        if (next is IHtmlAnchorElement)
        {
            return await host.Page(next.GetAttribute("href")!);
        }

        var form = next.Closest("form");
        Assert.NotNull(form);
        var fields = FormFields(form!);
        if (next.GetAttribute("name") is { } name) fields[name] = next.GetAttribute("value") ?? string.Empty;
        return await ReadPage(await host.Client.PostAsync(
            form!.GetAttribute("action") ?? "/stories", new FormUrlEncodedContent(fields)));
    }
}

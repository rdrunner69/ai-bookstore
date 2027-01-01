using System.Globalization;
using System.Text.RegularExpressions;
using AIBookstore.Application.Stories;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace AIBookstore.Web.Controllers;

public sealed class StorefrontController : Controller
{
    private const int MaxQuery = 100;

    private static readonly Regex PagePath = new("^(?<id>.+)/pages/(?<n>[^/]+)$", RegexOptions.Compiled);

    // Stands in for the child in sample pages: reads well in a story of any language.
    private const string SampleName = "Kim";

    // Story files name no language yet and all of them are English.
    private const string LibraryLanguage = "en";

    private readonly IStoryCatalog _catalog;
    private readonly IStorySearch _search;
    private readonly IStringLocalizer<Catalog> _catalogText;
    private readonly IStringLocalizer<Product> _productText;

    public StorefrontController(
        IStoryCatalog catalog,
        IStorySearch search,
        IStringLocalizer<Catalog> catalogText,
        IStringLocalizer<Product> productText)
    {
        _catalog = catalog;
        _search = search;
        _catalogText = catalogText;
        _productText = productText;
    }

    [HttpGet("/")]
    public IActionResult Landing() => View();

    [HttpGet("/stories")]
    public Task<IActionResult> Stories(string? ageGroup, string? tag, string? page, CancellationToken ct) =>
        LibraryAsync(ageGroup, tag, page, null, ct);

    // A parent may type the child's name: the text arrives in the body, is never logged and never put in a URL.
    [HttpPost("/stories")]
    [ValidateAntiForgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Search(CancellationToken ct)
    {
        // Read straight from the body: no model binding, so no binding logs or model state.
        var form = await Request.ReadFormAsync(ct);
        return await LibraryAsync(form["ageGroup"], form["tag"], form["page"], form["q"], ct);
    }

    // The id is the catalog id, which contains a slash. Only a listed id is ever read.
    // A catch-all must end its route, so /stories/{id}/pages/{n} is told apart here.
    [HttpGet("/stories/{**id}")]
    public async Task<IActionResult> Product(string id, CancellationToken ct)
    {
        var listed = await _catalog.ListAsync(null, ct);
        var info = listed.FirstOrDefault(s => s.Id == id);
        if (info is null && PagePath.Match(id) is { Success: true } path)
        {
            return await ReadPageAsync(
                listed.FirstOrDefault(s => s.Id == path.Groups["id"].Value), path.Groups["n"].Value, ct);
        }

        var text = info is null ? null : await _catalog.ReadAsync(info.Id, ct);
        var model = info is null || text is null ? null : Describe(info, text);
        return model is null ? StoryNotFound() : View("Product", model);
    }

    private async Task<IActionResult> ReadPageAsync(StoryInfo? info, string number, CancellationToken ct)
    {
        var text = info is null ? null : await _catalog.ReadAsync(info.Id, ct);
        if (info is null || text is null || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return StoryNotFound();
        }

        try
        {
            var story = StoryParser.Parse(text);
            var pages = PageSplitter.Split(StoryCleaner.Clean(story.Body, story.Title).Paragraphs, story.AgeGroup);
            if (n < 1 || n > pages.Count)
            {
                return StoryNotFound();
            }

            var page = pages[n - 1] with { Text = WithoutName(story, pages[n - 1].Text) };
            return View("Read", new ReadPageViewModel(
                info.Id, Title(info), story.AgeGroup, info.IsDraft, page, pages.Count));
        }
        catch (StoryFormatException)
        {
            return StoryNotFound();
        }
    }

    private ViewResult StoryNotFound()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("ProductNotFound");
    }

    // Template tokens are never shown raw: a sample name stands in for the child.
    private static string WithoutName(ParsedStory story, string text) =>
        story.IsTemplate && ChildName.TryCreate(SampleName, out var placeholder)
            ? Personaliser.Personalise(text, placeholder, ChildWording.Neutral)
            : text;

    private async Task<IActionResult> LibraryAsync(
        string? ageGroup, string? tag, string? page, string? query, CancellationToken ct)
    {
        var age = string.IsNullOrWhiteSpace(ageGroup) ? null : ageGroup;
        var theme = string.IsNullOrWhiteSpace(tag) ? null : tag;
        var words = query?.Trim() ?? string.Empty;
        if (words.Length > MaxQuery) words = words[..MaxQuery];

        // Unapproved drafts are only offered, labelled, on the personalise and product pages.
        var stories = (await _catalog.ListAsync(age, ct))
            .Where(s => !s.IsDraft)
            .Where(s => theme is null || (StoryTags.Controlled.Contains(theme) && s.Tags.Contains(theme)));
        var hits = _search.Search(stories, words, Title, TagLabels());

        var model = new StoryLibraryViewModel(age, []) { Tag = theme, Query = words, Total = hits.Count };
        var number = int.TryParse(page, out var asked) ? Math.Clamp(asked, 1, model.PageCount) : 1;
        var cards = hits
            .Skip((number - 1) * StoryLibraryViewModel.PageSize)
            .Take(StoryLibraryViewModel.PageSize)
            .Select(s => new StoryCard(s.Id, Title(s), s.AgeGroup))
            .ToList();

        return View("Stories", model with { Stories = cards, Page = number });
    }

    private string Title(StoryInfo story) =>
        story.IsTemplate
            ? PersonaliseViewModel.LabelFor(story.Title, _productText["ChildPlaceholder"])
            : story.Title;

    // A tag is found by its name in every language of the site, whatever the page language is.
    private Func<string, IEnumerable<string>> TagLabels()
    {
        var current = CultureInfo.CurrentUICulture;
        var labels = new List<(string Tag, string Label)>();
        try
        {
            foreach (var culture in SiteCultures.All)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                labels.AddRange(StoryTags.Controlled.Select(tag => (tag, _catalogText["Tag_" + tag].Value)));
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = current;
        }

        var byTag = labels.ToLookup(l => l.Tag, l => l.Label);
        return tag => byTag[tag];
    }

    private ProductViewModel? Describe(StoryInfo info, string text)
    {
        try
        {
            var story = StoryParser.Parse(text);
            var paragraphs = StoryCleaner.Clean(story.Body, story.Title).Paragraphs;
            var pages = PageSplitter.Split(paragraphs, story.AgeGroup);
            var sample = pages.Count == 0 ? string.Empty : WithoutName(story, pages[0].Text);

            return new ProductViewModel(
                info.Id,
                Title(info),
                story.AgeGroup,
                info.IsDraft,
                story.Tags.Where(StoryTags.Controlled.Contains).Distinct().ToList(),
                BookSizes.WordCount(paragraphs),
                sample,
                BookOptions.For(story.AgeGroup, story.IsTemplate, BookSizes.Fitting(paragraphs, story.AgeGroup, LibraryLanguage)));
        }
        catch (StoryFormatException)
        {
            // The file changed or cannot be laid out: treated like an unreadable story.
            return null;
        }
    }
}

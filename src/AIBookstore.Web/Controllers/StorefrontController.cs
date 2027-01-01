using System.Globalization;
using AIBookstore.Application.Stories;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace AIBookstore.Web.Controllers;

public sealed class StorefrontController : Controller
{
    private const int MaxQuery = 100;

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
    [HttpGet("/stories/{**id}")]
    public async Task<IActionResult> Product(string id, CancellationToken ct)
    {
        var info = (await _catalog.ListAsync(null, ct)).FirstOrDefault(s => s.Id == id);
        var text = info is null ? null : await _catalog.ReadAsync(info.Id, ct);
        var model = info is null || text is null ? null : Describe(info, text);
        if (model is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("ProductNotFound");
        }

        return View("Product", model);
    }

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
            var sample = pages.Count == 0 ? string.Empty : pages[0].Text;
            if (story.IsTemplate && ChildName.TryCreate(SampleName, out var placeholder))
            {
                sample = Personaliser.Personalise(sample, placeholder, ChildWording.Neutral);
            }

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

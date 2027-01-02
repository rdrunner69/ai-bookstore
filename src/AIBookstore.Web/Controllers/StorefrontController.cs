using System.Globalization;
using System.Text.RegularExpressions;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace AIBookstore.Web.Controllers;

public sealed class StorefrontController : Controller
{
    private const int MaxQuery = 100;
    private const string BookSuffix = "/book";

    private static readonly Regex PagePath = new("^(?<id>.+)/pages/(?<n>[^/]+)$", RegexOptions.Compiled);

    // Stands in for the child in sample pages: reads well in a story of any language.
    private const string SampleName = BookDocumentBuilder.SampleName;

    private readonly IStoryCatalog _catalog;
    private readonly IStorySearch _search;
    private readonly IStringLocalizer<Catalog> _catalogText;
    private readonly IStringLocalizer<Product> _productText;
    private readonly IBookDocumentBuilder _books;

    public StorefrontController(
        IStoryCatalog catalog,
        IStorySearch search,
        IStringLocalizer<Catalog> catalogText,
        IStringLocalizer<Product> productText,
        IBookDocumentBuilder books)
    {
        _catalog = catalog;
        _search = search;
        _catalogText = catalogText;
        _productText = productText;
        _books = books;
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
    // A catch-all must end its route, so /stories/{id}/pages/{n} and /stories/{id}/book are told apart here.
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

        if (info is null && id.EndsWith(BookSuffix, StringComparison.Ordinal))
        {
            return await BookAsync(listed.FirstOrDefault(s => s.Id == id[..^BookSuffix.Length]), ct);
        }

        var text = info is null ? null : await _catalog.ReadAsync(info.Id, ct);
        var model = info is null || text is null ? null : await DescribeAsync(info, text, ct);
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
            var (story, translation) = await _catalog.LocaliseAsync(info.Id, StoryParser.Parse(text), SiteLanguage, ct);
            var pages = PageSplitter.Split(
                StoryCleaner.Clean(story.Body, story.Title).Paragraphs, story.AgeGroup, story.Untranslated);
            if (n < 1 || n > pages.Count)
            {
                return StoryNotFound();
            }

            var page = pages[n - 1] with { Text = WithoutName(story, pages[n - 1].Text) };
            return View("Read", new ReadPageViewModel(
                info.Id, Title(story.Title, story.IsTemplate), story.AgeGroup, info.IsDraft, page, pages.Count)
            {
                Translation = translation,
                Untranslated = story.Untranslated
            });
        }
        catch (StoryFormatException)
        {
            return StoryNotFound();
        }
    }

    // The preview takes nothing from the request but the id: a template shows the sample name.
    private async Task<IActionResult> BookAsync(StoryInfo? info, CancellationToken ct)
    {
        var text = info is null ? null : await _catalog.ReadAsync(info.Id, ct);
        if (info is null || text is null)
        {
            return StoryNotFound();
        }

        try
        {
            var (story, translation) = await _catalog.LocaliseAsync(info.Id, StoryParser.Parse(text), SiteLanguage, ct);
            var result = _books.Build(new BookSource(
                story, info.Id, info.IsDraft, Child: null, DedicationKey: string.Empty, translation));
            if (result.Failure is BookFailure.InvalidStory or BookFailure.NameRequired)
            {
                return StoryNotFound();
            }

            var title = result.Document?.Title ?? Title(story.Title, story.IsTemplate);
            return View("Book", new BookViewModel(info.Id, title, info.IsDraft, result.Document)
            {
                Translation = translation,
                Untranslated = story.Untranslated
            });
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
        var listed = (await _catalog.ListAsync(age, ct))
            .Where(s => !s.IsDraft)
            .Where(s => theme is null || (StoryTags.Controlled.Contains(theme) && s.Tags.Contains(theme)));

        // Searched, sorted and shown in the language of the site.
        var stories = new List<StoryInfo>();
        var translations = new Dictionary<string, StoryTranslation>(StringComparer.Ordinal);
        foreach (var story in listed)
        {
            var (localised, translation) = await _catalog.LocaliseAsync(story, SiteLanguage, ct);
            stories.Add(localised);
            translations[localised.Id] = translation;
        }

        var hits = _search.Search(stories, words, Title, TagLabels());

        var model = new StoryLibraryViewModel(age, []) { Tag = theme, Query = words, Total = hits.Count };
        var number = int.TryParse(page, out var asked) ? Math.Clamp(asked, 1, model.PageCount) : 1;
        var cards = hits
            .Skip((number - 1) * StoryLibraryViewModel.PageSize)
            .Take(StoryLibraryViewModel.PageSize)
            .Select(s => new StoryCard(s.Id, Title(s), s.AgeGroup)
            {
                Translation = translations[s.Id],
                TitleIsEnglish = s.IsTitleUntranslated
            })
            .ToList();

        return View("Stories", model with { Stories = cards, Page = number });
    }

    private static string SiteLanguage => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private string Title(StoryInfo story) => Title(story.Title, story.IsTemplate);

    private string Title(string title, bool isTemplate) =>
        isTemplate ? PersonaliseViewModel.LabelFor(title, _productText["ChildPlaceholder"]) : title;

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

    private async Task<ProductViewModel?> DescribeAsync(StoryInfo info, string text, CancellationToken ct)
    {
        try
        {
            var (story, translation) = await _catalog.LocaliseAsync(info.Id, StoryParser.Parse(text), SiteLanguage, ct);
            var paragraphs = StoryCleaner.Clean(story.Body, story.Title).Paragraphs;
            var pages = PageSplitter.Split(paragraphs, story.AgeGroup, story.Untranslated);
            var sample = pages.Count == 0 ? string.Empty : WithoutName(story, pages[0].Text);

            return new ProductViewModel(
                info.Id,
                Title(story.Title, story.IsTemplate),
                story.AgeGroup,
                info.IsDraft,
                story.Tags.Where(StoryTags.Controlled.Contains).Distinct().ToList(),
                BookSizes.WordCount(paragraphs),
                sample,
                BookOptions.For(story.AgeGroup, story.IsTemplate, BookSizes.Fitting(paragraphs, story.AgeGroup, story.Language)))
            {
                Translation = translation,
                Untranslated = story.Untranslated,
                TooShortForPrint = ScreenPreview.For(paragraphs, story.AgeGroup, story.Language) is not null,
                SampleOriginal = pages.Count == 0 ? [] : pages[0].OriginalBlocks
            };
        }
        catch (StoryFormatException)
        {
            // The file changed or cannot be laid out: treated like an unreadable story.
            return null;
        }
    }
}

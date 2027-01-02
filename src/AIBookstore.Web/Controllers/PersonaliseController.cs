using System.Globalization;
using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace AIBookstore.Web.Controllers;

/// <summary>
/// The child's name is personal data: it arrives in a POST body, is used for this one response,
/// and is never logged, stored, put in a cookie or a URL.
/// </summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PersonaliseController : Controller
{
    private readonly IStoryCatalog _catalog;

    private readonly IStringLocalizer<Product> _text;

    private readonly IBookDocumentBuilder _books;

    public PersonaliseController(IStoryCatalog catalog, IStringLocalizer<Product> text, IBookDocumentBuilder books)
    {
        _catalog = catalog;
        _text = text;
        _books = books;
    }

    // Takes no parameters, so nothing in the address is ever picked up.
    [HttpGet("/personalise")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new PersonaliseViewModel(await ChoicesAsync(ct)));

    [HttpPost("/personalise")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Preview(CancellationToken ct)
    {
        var (model, story, name) = await ReadChoicesAsync(ct);
        if (story is null || name is null)
        {
            return View("Index", model);
        }

        var (shown, translation) = await _catalog.LocaliseAsync(model.StoryId!, story, SiteLanguage, ct);
        var cleaned = StoryCleaner.Clean(shown.Body, shown.Title);
        var pages = PageSplitter.Split(cleaned.Paragraphs, shown.AgeGroup, shown.Untranslated);
        var preview = new BookPreview(
            Personaliser.Personalise(shown.Title, name, model.Wording),
            model.Stories.First(s => s.Id == model.StoryId).IsDraft,
            shown.AgeGroup,
            Personaliser.Personalise(shown, pages, name, model.Wording),
            name)
        {
            Translation = translation,
            Untranslated = shown.Untranslated
        };

        return View("Index", model with { Preview = preview });
    }

    [HttpPost("/personalise/book")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(CancellationToken ct)
    {
        var (model, story, name) = await ReadChoicesAsync(ct);
        if (story is null || name is null)
        {
            return View("Index", model);
        }

        var id = model.StoryId!;
        var isDraft = model.Stories.First(s => s.Id == id).IsDraft;
        var (shown, translation) = await _catalog.LocaliseAsync(id, story, SiteLanguage, ct);
        var result = _books.Build(new BookSource(
            shown, id, isDraft, (name, model.Wording), DedicationKey: string.Empty, translation));
        if (result.Failure is BookFailure.InvalidStory or BookFailure.NameRequired)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("Index", model with { StoryNotFound = true });
        }

        // This address only answers a POST, so the language switch returns to the form.
        ViewData["ReturnUrl"] = Request.PathBase + "/personalise";
        var title = result.Document?.Title ?? Personaliser.Personalise(shown.Title, name, model.Wording);
        return View("Book", new BookViewModel(id, title, isDraft, result.Document)
        {
            IsPersonalised = true,
            Translation = translation,
            Untranslated = shown.Untranslated
        });
    }

    // Story and name are only given when both are usable; otherwise the model says why not.
    private async Task<(PersonaliseViewModel Model, ParsedStory? Story, ChildName? Name)> ReadChoicesAsync(
        CancellationToken ct)
    {
        // Read straight from the body: no model binding, so no binding logs or model state.
        var form = await Request.ReadFormAsync(ct);
        var storyId = form["storyId"].ToString();
        var wording = form["wording"].ToString() switch
        {
            "boy" => ChildWording.Boy,
            "girl" => ChildWording.Girl,
            _ => ChildWording.Neutral
        };
        var model = new PersonaliseViewModel(await ChoicesAsync(ct)) { StoryId = storyId, Wording = wording };

        // Only an id from the offered list is ever read.
        var choice = model.Stories.FirstOrDefault(s => s.Id == storyId);
        var text = choice is null ? null : await _catalog.ReadAsync(choice.Id, ct);
        var story = text is null ? null : StoryParser.Parse(text);
        if (choice is null || story is null || !story.IsTemplate)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return (model with { StoryNotFound = true }, null, null);
        }

        return ChildName.TryCreate(form["childName"].ToString(), out var name)
            ? (model, story, name)
            : (model with { NameError = true }, null, null);
    }

    private static string SiteLanguage => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private async Task<IReadOnlyList<StoryChoice>> ChoicesAsync(CancellationToken ct)
    {
        var choices = new List<StoryChoice>();
        foreach (var story in (await _catalog.ListAsync(null, ct)).Where(s => s.IsTemplate))
        {
            var (shown, _) = await _catalog.LocaliseAsync(story, SiteLanguage, ct);
            var label = PersonaliseViewModel.LabelFor(shown.Title, _text["ChildPlaceholder"]);
            choices.Add(new StoryChoice(story.Id, label, story.IsDraft));
        }

        return choices.OrderBy(s => s.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

using System.Globalization;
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

    public PersonaliseController(IStoryCatalog catalog, IStringLocalizer<Product> text)
    {
        _catalog = catalog;
        _text = text;
    }

    // Takes no parameters, so nothing in the address is ever picked up.
    [HttpGet("/personalise")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new PersonaliseViewModel(await ChoicesAsync(ct)));

    [HttpPost("/personalise")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Preview(CancellationToken ct)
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
            return View("Index", model with { StoryNotFound = true });
        }

        if (!ChildName.TryCreate(form["childName"].ToString(), out var name))
        {
            return View("Index", model with { NameError = true });
        }

        var (shown, translation) = await _catalog.LocaliseAsync(choice.Id, story, SiteLanguage, ct);
        story = shown;
        var cleaned = StoryCleaner.Clean(story.Body, story.Title);
        var pages = PageSplitter.Split(cleaned.Paragraphs, story.AgeGroup, story.Untranslated);
        var preview = new BookPreview(
            Personaliser.Personalise(story.Title, name, wording),
            choice.IsDraft,
            story.AgeGroup,
            Personaliser.Personalise(story, pages, name, wording))
        {
            Translation = translation,
            Untranslated = story.Untranslated
        };

        return View("Index", model with { Preview = preview });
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

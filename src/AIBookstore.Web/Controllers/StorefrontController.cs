using AIBookstore.Application.Stories;
using AIBookstore.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace AIBookstore.Web.Controllers;

public sealed class StorefrontController : Controller
{
    private readonly IStoryCatalog _catalog;

    public StorefrontController(IStoryCatalog catalog) => _catalog = catalog;

    [HttpGet("/")]
    public IActionResult Landing() => View();

    [HttpGet("/stories")]
    public async Task<IActionResult> Stories(string? ageGroup, CancellationToken ct)
    {
        var filter = string.IsNullOrWhiteSpace(ageGroup) ? null : ageGroup;
        var stories = await _catalog.ListAsync(filter, ct);
        // Unapproved drafts are only offered, labelled, on the personalise page.
        var sorted = stories.Where(s => !s.IsDraft).OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ToList();
        return View(new StoryLibraryViewModel(filter, sorted));
    }
}

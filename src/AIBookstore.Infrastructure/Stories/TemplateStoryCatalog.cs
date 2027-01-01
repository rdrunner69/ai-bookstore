using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Stories;

/// <summary>
/// The library plus a separate folder of personalised templates. Only templates are taken from
/// that folder; on a shared id the template wins.
/// </summary>
public sealed class TemplateStoryCatalog : IStoryCatalog
{
    private readonly IStoryCatalog _library;
    private readonly IStoryCatalog _templates;

    public TemplateStoryCatalog(IStoryCatalog library, IStoryCatalog templates)
    {
        _library = library;
        _templates = templates;
    }

    public async Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default)
    {
        var templates = (await _templates.ListAsync(ageGroup, ct))
            .Where(s => s.IsTemplate)
            .ToList();
        var ids = templates.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        return (await _library.ListAsync(ageGroup, ct))
            .Where(s => !ids.Contains(s.Id))
            .Concat(templates)
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<string?> ReadAsync(string storyId, CancellationToken ct = default) =>
        await _templates.ReadAsync(storyId, ct) ?? await _library.ReadAsync(storyId, ct);

    // From the same side as the story: a template must never show the text of the story it replaced.
    public async Task<ParsedStory?> ReadVariantAsync(string storyId, string language, CancellationToken ct = default) =>
        await _templates.ReadAsync(storyId, ct) is not null
            ? await _templates.ReadVariantAsync(storyId, language, ct)
            : await _library.ReadVariantAsync(storyId, language, ct);
}

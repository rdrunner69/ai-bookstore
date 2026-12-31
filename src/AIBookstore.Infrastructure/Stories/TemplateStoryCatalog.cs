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
    private readonly bool _drafts;

    public TemplateStoryCatalog(IStoryCatalog library, IStoryCatalog templates, bool drafts)
    {
        _library = library;
        _templates = templates;
        _drafts = drafts;
    }

    public async Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default)
    {
        var templates = (await _templates.ListAsync(ageGroup, ct))
            .Where(s => s.IsTemplate)
            .Select(s => s with { IsDraft = _drafts })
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
}

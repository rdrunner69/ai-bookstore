using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Writing;

// Design section 8.3: renders a complete draft as a template story and checks it fits the book. No model call.
public sealed partial class StoryWriter
{
    private const string FinishStage = "finish";

    public Task<WrittenStory> Finish(StoryDraft draft, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!draft.IsComplete)
        {
            throw new StoryWritingException("incomplete", FinishStage);
        }

        // A story that never names the child is not personalised.
        if (!draft.Paragraphs.Any(p => p.Text.Contains("{name}", StringComparison.Ordinal)))
        {
            throw new StoryWritingException("name_missing", FinishStage);
        }

        var request = draft.Request;
        var fileText = Render(draft);
        var body = Checked(fileText).Body.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var plan = BookPlanner.Plan(body, request.AgeGroup, request.Language, request.PageCount);
        if (plan.Rejection is { } rejection)
        {
            throw new StoryWritingException(rejection.ToString(), FinishStage);
        }

        return Task.FromResult(new WrittenStory(fileText, plan, draft.Warnings));
    }

    private static string Render(StoryDraft draft)
    {
        var request = draft.Request;
        var lines = new List<string>
        {
            $"TITLE: {OneLine(draft.Outline.Title)}",
            $"TAGS: {string.Join(", ", request.InterestIds.Prepend(request.GenreId))}",
            $"AGE: {request.AgeGroup}",
            "KIND: template",
            $"LANGUAGE: {request.Language}",
            "SOURCE: AI Bookstore",
            "---"
        };

        foreach (var scene in draft.Outline.Events)
        {
            lines.Add($"[art: {ArtText(scene.Art)}]");
            foreach (var paragraph in draft.Paragraphs.Where(p => p.EventId == scene.Id).OrderBy(p => p.Index))
            {
                lines.Add(paragraph.Text);
                lines.Add(string.Empty);
            }
        }

        return string.Join('\n', lines);
    }

    // The outline is model output: a line break must not start a new header or body line.
    private static string OneLine(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // Art notes are never personalised, so they carry no braces; brackets would end the note early.
    private static string ArtText(string art) =>
        OneLine(string.Concat(art.Where(c => c is not ('{' or '}' or '[' or ']'))));

    // The parser also validates the title and body as a personalisable template.
    private static ParsedStory Checked(string fileText)
    {
        try
        {
            return StoryParser.Parse(fileText);
        }
        catch (Exception e) when (e is StoryFormatException or NotPersonalisableException)
        {
            throw new StoryWritingException("invalid_template", FinishStage);
        }
    }
}

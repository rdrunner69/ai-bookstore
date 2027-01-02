using System.Text.Json;

namespace AIBookstore.Application.Writing;

// Design sections 5 and 9: warnings for the human reviewer. The text is never changed.
public sealed partial class StoryWriter
{
    private const string ReviewUnavailable = "review_unavailable";

    private const string ReviewInstruction = """
        Check the numbered paragraphs of a children's story for contradictions, people or things that appear
        without introduction, and loose ends. The data also describes the characters and places.
        {name} stands for the child's name; it is correct as written. Do not rewrite the text.
        Return one finding per problem with the paragraph number. Return an empty list if there is no problem.
        """;

    private const string ReviewSchema = """
        {"type":"object","required":["findings"],
         "properties":{"findings":{"type":"array","items":{"type":"object","required":["paragraph","problem"],
           "properties":{"paragraph":{"type":"integer"},"problem":{"type":"string"}}}}}}
        """;

    // One call for a short story; a long one is sent in parts so that each fits the model's context.
    public async Task<IReadOnlyList<ReviewFinding>> ReviewAsync(StoryDraft draft, CancellationToken ct = default)
    {
        var findings = new List<ReviewFinding>();
        var unavailable = false;

        foreach (var data in ReviewParts(draft))
        {
            if (await AskReviewAsync(data, ct) is { } found)
            {
                // A number that names no paragraph is kept as a finding about the whole story (0).
                findings.AddRange(found.Select(f =>
                    f.Paragraph >= 1 && f.Paragraph <= draft.Paragraphs.Count ? f : f with { Paragraph = 0 }));
            }
            else
            {
                unavailable = true;
            }
        }

        if (unavailable)
        {
            findings.Add(new ReviewFinding(0, ReviewUnavailable));
        }

        return findings;
    }

    // Null when both replies are unreadable. Transport errors and cancellation propagate.
    private async Task<IReadOnlyList<ReviewFinding>?> AskReviewAsync(string data, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var reply = await _ai.CompleteJsonAtAsync(ReviewInstruction, data, ReviewSchema, 0, ct);
            if (ReplyReader.Read<ReviewReply>(reply) is { } read)
            {
                return read.Findings;
            }
        }

        return null;
    }

    private static IEnumerable<string> ReviewParts(StoryDraft draft)
    {
        var outline = draft.Outline;

        string Data(IEnumerable<object> paragraphs) => JsonSerializer.Serialize(
            new
            {
                draft.Request.Language,
                outline.Title,
                outline.Premise,
                characters = outline.Characters.Select(c => new { c.Name, c.Role, c.FixedTraits }),
                places = outline.Places.Select(p => new { p.Name, p.FixedFeatures }),
                paragraphs
            },
            ReplyReader.Json);

        var limit = MaxPromptLength - ReviewInstruction.Length;
        var part = new List<object>();

        for (var index = 0; index < draft.Paragraphs.Count; index++)
        {
            var next = new { paragraph = index + 1, text = draft.Paragraphs[index].Text };
            if (part.Count > 0 && Data(part.Append(next)).Length > limit)
            {
                yield return Data(part);
                part.Clear();
            }

            part.Add(next);
        }

        if (part.Count > 0)
        {
            yield return Data(part);
        }
    }

    private sealed record ReviewReply(IReadOnlyList<ReviewFinding> Findings);
}

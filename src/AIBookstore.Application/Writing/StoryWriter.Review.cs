using System.Diagnostics;
using System.Text.Json;

namespace AIBookstore.Application.Writing;

// Design sections 5 and 9: warnings for the human reviewer. The text is never changed.
public sealed partial class StoryWriter
{
    private const string ReviewUnavailable = "review_unavailable";
    private const int MaxSummaryLength = 200;
    private const string ReviewRetry =
        "\nThe previous reply was rejected. Correct these faults: unreadable_reply";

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

        var parts = ReviewParts(draft);
        for (var index = 0; index < parts.Count; index++)
        {
            var instruction = PartInstruction(index + 1, parts.Count);
            if (await AskReviewAsync(instruction, parts[index], ct) is { } found)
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
    private async Task<IReadOnlyList<ReviewFinding>?> AskReviewAsync(
        string instruction, string data, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var prompt = attempt == 1 ? instruction : instruction + ReviewRetry;
            var timer = Stopwatch.StartNew();
            var reply = await _ai.CompleteJsonAtAsync(prompt, data, ReviewSchema, 0, ct);
            var duration = timer.Elapsed;
            var read = ReplyReader.Read<ReviewReply>(reply);
            Report("review", attempt, read is null ? "unreadable_reply" : null, duration);
            if (read is not null)
            {
                return read.Findings;
            }
        }

        return null;
    }

    // A story that fits in one call keeps the plain instruction.
    private static string PartInstruction(int number, int total)
    {
        if (total == 1)
        {
            return ReviewInstruction;
        }

        var instruction = $"{ReviewInstruction}\nThis is part {number} of {total} of the story.";
        if (number > 1)
        {
            instruction += " earlierEvents summarises what happened before this part.";
        }

        // A thread may close in a later part.
        return number < total ? instruction + " Do not report open threads or loose ends." : instruction;
    }

    private static List<string> ReviewParts(StoryDraft draft)
    {
        var outline = draft.Outline;

        // The first event and the one just before the part, shortened; never one still to come.
        string[] Earlier(int start)
        {
            if (start == 0)
            {
                return [];
            }

            var previous = outline.Events.First(e => e.Id == draft.Paragraphs[start - 1].EventId);
            return new[] { outline.Events[0], previous }
                .Distinct()
                .Select(e => e.Summary.Length <= MaxSummaryLength ? e.Summary : e.Summary[..MaxSummaryLength])
                .ToArray();
        }

        string Data(int start, IEnumerable<object> paragraphs) => JsonSerializer.Serialize(
            new
            {
                draft.Request.Language,
                outline.Title,
                outline.Premise,
                characters = outline.Characters.Select(c => new { c.Name, c.Role, c.FixedTraits }),
                places = outline.Places.Select(p => new { p.Name, p.FixedFeatures }),
                earlierEvents = Earlier(start),
                paragraphs
            },
            ReplyReader.Json);

        var all = draft.Paragraphs.Select((p, i) => (object)new { paragraph = i + 1, text = p.Text }).ToArray();
        var whole = Data(0, all);
        if (whole.Length <= MaxPromptLength - ReviewInstruction.Length - ReviewRetry.Length)
        {
            return [whole];
        }

        // Room for the longest part instruction (a middle part) and the retry.
        var limit = MaxPromptLength - PartInstruction(9_998, 9_999).Length - ReviewRetry.Length;
        var parts = new List<string>();
        var part = new List<object>();
        var start = 0;

        for (var index = 0; index < all.Length; index++)
        {
            if (part.Count > 0 && Data(start, part.Append(all[index])).Length > limit)
            {
                parts.Add(Data(start, part));
                part.Clear();
                start = index;
            }

            part.Add(all[index]);
        }

        parts.Add(Data(start, part));
        return parts;
    }

    private sealed record ReviewReply(IReadOnlyList<ReviewFinding> Findings);
}

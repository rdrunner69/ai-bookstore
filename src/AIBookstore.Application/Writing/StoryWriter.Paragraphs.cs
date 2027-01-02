using System.Diagnostics;

namespace AIBookstore.Application.Writing;

public sealed partial class StoryWriter
{
    // Instruction plus data; the model runs with a small context (design 7.4).
    private const int MaxPromptLength = 12_000;

    public async Task<StoryDraft> WriteNextParagraphAsync(StoryDraft draft, CancellationToken ct = default)
    {
        var slots = ParagraphSlots.For(draft.Request, draft.Outline);
        var index = draft.Paragraphs.Count;
        if (index >= slots.Count)
        {
            throw new InvalidOperationException("Every paragraph of this draft is written.");
        }

        var slot = slots[index];
        var scene = draft.Outline.Events[slot.EventIndex];
        var text = await AskParagraphAsync(draft, slot, scene.Id, index, ct);
        var warnings = ParagraphChecks.Warnings(draft.Request, text)
            .Select(code => new StoryWarning(code, scene.Id, index));

        return draft with
        {
            Paragraphs = [.. draft.Paragraphs, new WrittenParagraph(scene.Id, index, text)],
            Warnings = [.. draft.Warnings, .. warnings]
        };
    }

    // One call and at most one retry that names the faults. Transport errors and cancellation propagate.
    private async Task<string> AskParagraphAsync(
        StoryDraft draft, ParagraphSlot slot, string eventId, int index, CancellationToken ct)
    {
        var instruction = StoryPrompts.Paragraph(draft.Request);
        var prompt = instruction;
        var faults = string.Empty;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var timer = Stopwatch.StartNew();
            var reply = await _ai.CompleteJsonAtAsync(
                prompt,
                ParagraphData.For(draft, slot, MaxPromptLength - prompt.Length),
                StoryPrompts.ParagraphSchema,
                _options.CreativeTemperature,
                ct);
            var duration = timer.Elapsed;

            faults = "unreadable_reply";
            if (ReplyReader.Read<ParagraphReply>(reply) is { } read)
            {
                var text = read.Paragraph.Trim();
                var found = ParagraphChecks.Faults(draft, text);
                if (found.Count == 0)
                {
                    Report("paragraph", attempt, null, duration);
                    return text;
                }

                faults = string.Join("; ", found);
            }

            Report("paragraph", attempt, faults, duration);
            prompt = $"{instruction}\nThe previous reply was rejected. Correct these faults: {faults}";
        }

        throw new StoryWritingException(faults, "paragraph", eventId, index);
    }

    private sealed record ParagraphReply(string Paragraph);
}

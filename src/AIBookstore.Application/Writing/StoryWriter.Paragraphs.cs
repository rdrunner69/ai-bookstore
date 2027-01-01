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

        var instruction = StoryPrompts.Paragraph(draft.Request);
        var text = await _ai.CompleteJsonAtAsync(
            instruction,
            ParagraphData.For(draft, slot, MaxPromptLength - instruction.Length),
            StoryPrompts.ParagraphSchema,
            _options.CreativeTemperature,
            ct);

        var reply = ReplyReader.Read<ParagraphReply>(text)
            ?? throw new StoryWritingException("unreadable_reply", "paragraph", scene.Id, index);

        return draft with
        {
            Paragraphs = [.. draft.Paragraphs, new WrittenParagraph(scene.Id, index, reply.Paragraph)]
        };
    }

    private sealed record ParagraphReply(string Paragraph);
}

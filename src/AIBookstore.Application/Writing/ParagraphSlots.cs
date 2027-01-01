namespace AIBookstore.Application.Writing;

// One paragraph still to be written: Number of Count within its event.
internal sealed record ParagraphSlot(int EventIndex, int Number, int Count);

// Code alone decides how many paragraphs an event gets (design 7.3).
internal static class ParagraphSlots
{
    private const int MaxPerEvent = 3;

    public static IReadOnlyList<ParagraphSlot> For(StoryRequest request, StoryOutline outline)
    {
        var (min, max) = ParagraphBand.For(request.AgeGroup, request.Language);
        var middle = (min + max) / 2.0;

        return outline.Events
            .SelectMany((scene, index) =>
            {
                var rounded = (int)Math.Round(scene.Words / middle, MidpointRounding.AwayFromZero);
                var count = Math.Clamp(rounded, 1, MaxPerEvent);
                return Enumerable.Range(1, count).Select(number => new ParagraphSlot(index, number, count));
            })
            .ToArray();
    }
}

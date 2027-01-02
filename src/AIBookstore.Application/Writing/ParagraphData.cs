using System.Text.Json;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Writing;

// The data of one paragraph call (design 7.4). Facts that nobody present knows
// and this event does not reveal are left out.
internal static class ParagraphData
{
    private const int VerbatimParagraphs = 2;

    // maxLength is met by dropping the oldest summaries; nothing else is cut.
    public static string For(StoryDraft draft, ParagraphSlot slot, int maxLength, string? tooLong = null)
    {
        var outline = draft.Outline;
        var scene = outline.Events[slot.EventIndex];
        var state = KnowledgeState.Before(outline, slot.EventIndex);
        var place = outline.Places.First(p => p.Id == scene.PlaceId);
        var previousPlaceId = slot.EventIndex > 0 ? outline.Events[slot.EventIndex - 1].PlaceId : scene.PlaceId;

        string[] Texts(IEnumerable<string> factIds) =>
            outline.Facts.Where(f => factIds.Contains(f.Id)).Select(f => f.Text).ToArray();

        var characters = outline.Characters
            .Where(c => scene.PresentIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Role,
                c.Want,
                c.FixedTraits,
                knows = Texts(state.Known.TryGetValue(c.Id, out var known) ? known : []),
                learnsNow = Texts(scene.Learns.Where(l => l.CharacterId == c.Id).Select(l => l.FactId))
            })
            .ToArray();

        var objectIds = scene.UsedObjectIds.Concat(scene.Changes.Select(c => c.ObjectId)).ToHashSet();
        var threadIds = state.OpenThreads.Concat(scene.Opens).ToHashSet();
        var earlier = outline.Events.Take(slot.EventIndex).Select(e => e.Summary).ToList();

        string Serialize() => JsonSerializer.Serialize(
            new
            {
                outline.Title,
                outline.Premise,
                outline.Theme,
                characters,
                place = new { place.Name, place.FixedFeatures },
                movedFrom = previousPlaceId == scene.PlaceId
                    ? null
                    : outline.Places.First(p => p.Id == previousPlaceId).Name,
                objects = outline.Objects.Where(o => objectIds.Contains(o.Id)).Select(o => o.Name),
                openThreads = outline.Threads.Where(t => threadIds.Contains(t.Id)).Select(t => t.Question),
                earlierEvents = earlier,
                thisEvent = scene.Summary,
                shownNow = Texts(scene.Shows),
                nextEvent = outline.Events.ElementAtOrDefault(slot.EventIndex + 1)?.Summary,
                previousParagraphs = draft.Paragraphs.TakeLast(VerbatimParagraphs).Select(p => p.Text),
                paragraph = $"{slot.Number} of {slot.Count}",
                words = WordTarget(draft, slot),
                tooLongParagraph = tooLong
            },
            ReplyReader.Json);

        var data = Serialize();
        while (data.Length > maxLength && earlier.Count > 0)
        {
            earlier.RemoveAt(0);
            data = Serialize();
        }

        return data;
    }

    // The words still open in the event, shared by the slots still open, inside the age band.
    public static int WordTarget(StoryDraft draft, ParagraphSlot slot)
    {
        var (min, max) = ParagraphBand.For(draft.Request.AgeGroup, draft.Request.Language);
        var scene = draft.Outline.Events[slot.EventIndex];
        var written = draft.Paragraphs
            .Where(p => p.EventId == scene.Id)
            .Sum(p => PageSplitter.CountWords(p.Text));

        return Math.Clamp((scene.Words - written) / (slot.Count - slot.Number + 1), min, max);
    }
}

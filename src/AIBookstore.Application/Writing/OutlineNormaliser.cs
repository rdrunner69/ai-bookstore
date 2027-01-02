namespace AIBookstore.Application.Writing;

// Safe, deterministic repairs of known local-model slips, applied before validation.
// Anything that is not one of these stays as it is, so the validator still reports it.
internal static class OutlineNormaliser
{
    private const string NameToken = "{name}";

    public static StoryOutline Declarations(StoryOutline outline)
    {
        var (characters, places) = Holders(outline);

        return outline with
        {
            Objects = outline.Objects.Select(item =>
            {
                var (owner, place) = Location(item.OwnerId, item.PlaceId, characters, places);

                // Both valid: the object follows its owner.
                if (owner is not null && place is not null && characters.Contains(owner) && places.Contains(place))
                {
                    place = null;
                }

                return item with { OwnerId = owner, PlaceId = place };
            }).ToArray()
        };
    }

    // Repairs the events of the beat just written; earlier events were accepted already.
    public static StoryOutline Beat(
        StoryOutline outline, StoryRequest request, GenreDefinition genre, GenreBeat beat, int firstNewEvent)
    {
        var (characters, places) = Holders(outline);
        var facts = outline.Facts.Select(f => f.Id).ToHashSet();
        var objects = outline.Objects.Select(o => o.Id).ToHashSet();
        var hero = request.Language == "de" ? "die Hauptfigur" : "the hero";

        // Where each object is before the next change.
        var current = KnowledgeState.Before(outline, firstNewEvent).Objects.ToDictionary();

        ObjectChange Located(ObjectChange change)
        {
            var (owner, place) = Location(change.OwnerId, change.PlaceId, characters, places);

            // Both valid: the side that differs is what changes. If that is not one side, the fault stays.
            if (owner is not null && place is not null && characters.Contains(owner) && places.Contains(place)
                && current.TryGetValue(change.ObjectId, out var before)
                && owner != before.OwnerId != (place != before.PlaceId))
            {
                (owner, place) = owner != before.OwnerId ? (owner, (string?)null) : (null, place);
            }

            current[change.ObjectId] = new ObjectState(owner, place, change.Destroyed);
            return change with { OwnerId = owner, PlaceId = place };
        }

        var events = outline.Events.Skip(firstNewEvent).Select(scene => scene with
        {
            Art = scene.Art?.Replace(NameToken, hero)!,
            Shows = scene.Shows.Where(id => facts.Contains(id) || !objects.Contains(id)).ToArray(),
            Changes = scene.Changes.Select(Located).ToArray()
        }).ToArray();

        long shares = genre.Beats.Sum(b => b.Share);
        var budget = (int)(outline.TargetWords * (long)beat.Share / shares);
        var range = WordBudget.BeatRange(outline.TargetWords, beat.Share, shares);
        return outline with
        {
            Events = [.. outline.Events.Take(firstNewEvent), .. FitWords(events, request, budget, range)]
        };
    }

    private static (HashSet<string> Characters, HashSet<string> Places) Holders(StoryOutline outline) =>
        (outline.Characters.Select(c => c.Id).ToHashSet(), outline.Places.Select(p => p.Id).ToHashSet());

    private static (string? Owner, string? Place) Location(
        string? owner, string? place, HashSet<string> characters, HashSet<string> places)
    {
        owner = string.IsNullOrWhiteSpace(owner) ? null : owner;
        place = string.IsNullOrWhiteSpace(place) ? null : place;

        if (owner is not null && place is null && !characters.Contains(owner) && places.Contains(owner))
        {
            return (null, owner);
        }

        if (place is not null && owner is null && !places.Contains(place) && characters.Contains(place))
        {
            return (place, null);
        }

        return (owner, place);
    }

    // Scales the event lengths to the beat budget when a length or the sum is off,
    // unless this number of events cannot meet the budget at all.
    private static StoryEvent[] FitWords(
        StoryEvent[] events, StoryRequest request, int budget, (long Lowest, long Highest) range)
    {
        var (min, paragraphMax) = ParagraphBand.For(request.AgeGroup, request.Language);
        var max = 3 * paragraphMax;
        var sum = events.Sum(e => (long)e.Words);

        var fits = events.All(e => e.Words >= min && e.Words <= max) && sum >= range.Lowest && sum <= range.Highest;
        var impossible = (long)events.Length * min > range.Highest || (long)events.Length * max < range.Lowest;
        if (events.Length == 0 || fits || impossible)
        {
            return events;
        }

        var total = events.Sum(e => (long)Math.Max(e.Words, 0));
        var words = events
            .Select(e => total == 0 ? budget / events.Length : (double)Math.Max(e.Words, 0) * budget / total)
            .Select(w => Math.Clamp((int)Math.Round(w), min, max))
            .ToArray();

        // What rounding and clamping left over goes to the largest event.
        var largest = Array.IndexOf(words, words.Max());
        words[largest] = Math.Clamp(words[largest] + budget - words.Sum(), min, max);

        // A reply too lopsided to repair this way keeps its numbers, and its faults.
        var fitted = words.Sum(w => (long)w);
        if (fitted < range.Lowest || fitted > range.Highest)
        {
            return events;
        }

        return events.Select((e, index) => e with { Words = words[index] }).ToArray();
    }
}

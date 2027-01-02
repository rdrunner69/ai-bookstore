namespace AIBookstore.Application.Writing;

// Carries a code and a place only: no story text.
public sealed record OutlineFault(string Code, string? EventId);

// The hard rules of design section 8.1. No model call.
public static class OutlineValidator
{
    private const string NameToken = "{name}";
    private const string HeroRole = "hero";
    private const string OpenEndingAgeGroup = "age15-18";

    public static IReadOnlyList<OutlineFault> Validate(
        StoryOutline outline, StoryRequest request, GenreDefinition genre) =>
        ValidatePartial(outline, request, genre, genre.Beats.Count);

    // For an outline built beat by beat: only the beats written so far have a word budget to meet,
    // and threads have to be closed only after the last one.
    internal static IReadOnlyList<OutlineFault> ValidatePartial(
        StoryOutline outline, StoryRequest request, GenreDefinition genre, int beatsWritten)
    {
        var faults = new List<OutlineFault>();

        CheckIds(outline, faults);
        CheckDeclarations(outline, faults);
        CheckText(outline, faults);
        if (ParagraphChecks.MisusesName(outline.Title ?? string.Empty, request.Language))
        {
            faults.Add(new OutlineFault("name_form", null));
        }

        CheckEvents(outline, genre, faults);
        if (beatsWritten == genre.Beats.Count)
        {
            CheckThreadsClosed(outline, request, faults);
        }

        CheckEventWords(outline, request, faults);
        CheckBeatWords(outline, genre, beatsWritten, faults);

        return faults;
    }

    private static void CheckIds(StoryOutline outline, List<OutlineFault> faults)
    {
        void Unique(IEnumerable<string> ids, bool areEvents)
        {
            var seen = new HashSet<string>();
            foreach (var id in ids)
            {
                if (!seen.Add(id))
                {
                    faults.Add(new OutlineFault("duplicate_id", areEvents ? id : null));
                }
            }
        }

        Unique(outline.Characters.Select(c => c.Id), false);
        Unique(outline.Places.Select(p => p.Id), false);
        Unique(outline.Objects.Select(o => o.Id), false);
        Unique(outline.Threads.Select(t => t.Id), false);
        Unique(outline.Facts.Select(f => f.Id), false);
        Unique(outline.Events.Select(e => e.Id), true);
    }

    // Rules for what is declared before the first event.
    private static void CheckDeclarations(StoryOutline outline, List<OutlineFault> faults)
    {
        if (outline.Characters.Count(c => c.Role == HeroRole) != 1)
        {
            faults.Add(new OutlineFault("hero_count", null));
        }

        var characters = outline.Characters.Select(c => c.Id).ToHashSet();
        var places = outline.Places.Select(p => p.Id).ToHashSet();
        var facts = outline.Facts.Select(f => f.Id).ToHashSet();

        if (outline.Characters.SelectMany(c => c.KnowsAtStart).Any(id => !facts.Contains(id)))
        {
            faults.Add(new OutlineFault("unknown_reference", null));
        }

        foreach (var item in outline.Objects)
        {
            if ((item.OwnerId is null) == (item.PlaceId is null))
            {
                faults.Add(new OutlineFault("object_location", null));
            }

            if ((item.OwnerId is not null && !characters.Contains(item.OwnerId))
                || (item.PlaceId is not null && !places.Contains(item.PlaceId)))
            {
                faults.Add(new OutlineFault("unknown_reference", null));
            }
        }
    }

    // Required text is not empty and the only braces are the name token; art has none at all.
    private static void CheckText(StoryOutline outline, List<OutlineFault> faults)
    {
        void Check(string? eventId, bool nameAllowed, params string[] texts)
        {
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    faults.Add(new OutlineFault("empty_text", eventId));
                    continue;
                }

                var rest = nameAllowed ? text.Replace(NameToken, string.Empty) : text;
                if (rest.AsSpan().IndexOfAny('{', '}') >= 0)
                {
                    faults.Add(new OutlineFault("braces", eventId));
                }
            }
        }

        Check(null, true, outline.Title, outline.Premise, outline.Theme);

        foreach (var character in outline.Characters)
        {
            Check(null, true, character.Id, character.Name, character.Role, character.Want);
            Check(null, true, character.FixedTraits.ToArray());
        }

        foreach (var place in outline.Places)
        {
            Check(null, true, place.Id, place.Name);
            Check(null, true, place.FixedFeatures.ToArray());
        }

        foreach (var item in outline.Objects)
        {
            Check(null, true, item.Id, item.Name);
        }

        foreach (var thread in outline.Threads)
        {
            Check(null, true, thread.Id, thread.Question);
        }

        foreach (var fact in outline.Facts)
        {
            Check(null, true, fact.Id, fact.Text);
        }

        foreach (var scene in outline.Events)
        {
            Check(scene.Id, true, scene.Id, scene.Summary);
            Check(scene.Id, false, scene.Art);
        }
    }

    // References, presence, knowledge, objects and thread order, event by event.
    // An unknown reference is reported once and not judged by the other rules.
    private static void CheckEvents(StoryOutline outline, GenreDefinition genre, List<OutlineFault> faults)
    {
        var characters = outline.Characters.Select(c => c.Id).ToHashSet();
        var places = outline.Places.Select(p => p.Id).ToHashSet();
        var objects = outline.Objects.Select(o => o.Id).ToHashSet();
        var threads = outline.Threads.Select(t => t.Id).ToHashSet();
        var facts = outline.Facts.Select(f => f.Id).ToHashSet();
        var clues = outline.Facts.Where(f => f.IsClue).Select(f => f.Id).ToHashSet();
        var beats = genre.Beats.Select(b => b.Id).ToHashSet();

        var opened = new HashSet<string>();
        var closed = new HashSet<string>();

        for (var index = 0; index < outline.Events.Count; index++)
        {
            var scene = outline.Events[index];
            var before = KnowledgeState.Before(outline, index);

            void Fault(string code) => faults.Add(new OutlineFault(code, scene.Id));

            void Known(HashSet<string> ids, IEnumerable<string?> references)
            {
                if (references.Any(id => id is not null && !ids.Contains(id)))
                {
                    Fault("unknown_reference");
                }
            }

            // Writing a paragraph looks the place up, so an event cannot be without one.
            if (scene.PlaceId is null)
            {
                Fault("unknown_reference");
            }

            var uses = scene.Learns.Concat(scene.Uses).ToArray();
            Known(beats, [scene.BeatId]);
            Known(places, scene.Changes.Select(c => c.PlaceId).Append(scene.PlaceId));
            Known(characters, scene.PresentIds
                .Concat(uses.Select(u => u.CharacterId))
                .Concat(scene.Changes.Select(c => c.OwnerId)!));
            Known(facts, uses.Select(u => u.FactId).Concat(scene.Shows));
            Known(objects, scene.UsedObjectIds.Concat(scene.Changes.Select(c => c.ObjectId)));
            Known(threads, scene.Opens.Concat(scene.Closes));

            if (uses.Any(u => characters.Contains(u.CharacterId) && !scene.PresentIds.Contains(u.CharacterId)))
            {
                Fault("not_present");
            }

            foreach (var use in scene.Uses.Where(u => characters.Contains(u.CharacterId) && facts.Contains(u.FactId)))
            {
                var knows = before.Known.TryGetValue(use.CharacterId, out var known) && known.Contains(use.FactId);
                if (!knows && !scene.Learns.Contains(use))
                {
                    Fault("fact_unknown");
                }

                // A clue counts only once the reader has seen it in an earlier event.
                if (clues.Contains(use.FactId) && !before.ReaderFacts.Contains(use.FactId))
                {
                    Fault("clue_not_shown");
                }
            }

            foreach (var id in scene.UsedObjectIds)
            {
                if (before.Objects.TryGetValue(id, out var item)
                    && (item.Destroyed
                        || (item.PlaceId != scene.PlaceId
                            && (item.OwnerId is null || !scene.PresentIds.Contains(item.OwnerId)))))
                {
                    Fault("object_unavailable");
                }
            }

            if (scene.Changes.Any(c => !c.Destroyed && (c.OwnerId is null) == (c.PlaceId is null)))
            {
                Fault("object_location");
            }

            // Opened first, so one event may open and close a thread.
            opened.UnionWith(scene.Opens);
            foreach (var id in scene.Closes.Where(threads.Contains))
            {
                var isNew = closed.Add(id);
                if (!isNew || !opened.Contains(id))
                {
                    Fault("thread_order");
                }
            }
        }
    }

    // Only the oldest group may leave one thread open, and only one marked for it.
    private static void CheckThreadsClosed(StoryOutline outline, StoryRequest request, List<OutlineFault> faults)
    {
        var closed = outline.Events.SelectMany(e => e.Closes).ToHashSet();
        var left = outline.Threads.Where(t => !closed.Contains(t.Id)).ToArray();

        var allowed = left.Length == 0
            || (left.Length == 1 && left[0].MayStayOpen && request.AgeGroup == OpenEndingAgeGroup);
        if (!allowed)
        {
            faults.Add(new OutlineFault("thread_open", null));
        }
    }

    private static void CheckEventWords(StoryOutline outline, StoryRequest request, List<OutlineFault> faults)
    {
        var (min, max) = ParagraphBand.For(request.AgeGroup, request.Language);

        foreach (var scene in outline.Events.Where(e => e.Words < min || e.Words > 3 * max))
        {
            faults.Add(new OutlineFault("words_out_of_range", scene.Id));
        }
    }

    // Each beat stays within 10 % of its share of the target. Whole numbers, so the edge is exact.
    private static void CheckBeatWords(
        StoryOutline outline, GenreDefinition genre, int beatsWritten, List<OutlineFault> faults)
    {
        long shares = genre.Beats.Sum(b => b.Share);

        foreach (var beat in genre.Beats.Take(beatsWritten))
        {
            long words = outline.Events.Where(e => e.BeatId == beat.Id).Sum(e => e.Words);
            long budget = (long)outline.TargetWords * beat.Share;
            if (Math.Abs(words * shares - budget) * 10 > budget)
            {
                faults.Add(new OutlineFault("beat_words", null));
            }
        }
    }
}

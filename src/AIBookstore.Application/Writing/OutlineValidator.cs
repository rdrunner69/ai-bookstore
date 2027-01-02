namespace AIBookstore.Application.Writing;

// Carries a code and a place only: no story text.
public sealed record OutlineFault(string Code, string? EventId)
{
    // What to change, for the retry prompt only. Names fields and ids, never other model text.
    // Ids are model output: never put this into a reason, an exception or a log.
    public string? Hint { get; init; }
}

// The hard rules of design section 8.1. No model call.
public static partial class OutlineValidator
{
    private const string NameToken = "{name}";
    private const string HeroRole = "hero";
    internal const string OpenEndingAgeGroup = "age15-18";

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
            faults.Add(new OutlineFault("name_form", null)
            {
                Hint = "title: add no suffix or apostrophe to {name}."
            });
        }

        CheckEvents(outline, genre, faults);
        if (beatsWritten == genre.Beats.Count)
        {
            CheckThreadsClosed(outline, request, faults);
        }

        CheckEventWords(outline, request, faults);
        CheckBeatWords(outline, request, genre, beatsWritten, faults);

        return faults;
    }

    private static void CheckIds(StoryOutline outline, List<OutlineFault> faults)
    {
        void Unique(string kind, IEnumerable<string> ids, bool areEvents)
        {
            var seen = new HashSet<string>();
            foreach (var id in ids)
            {
                if (!seen.Add(id))
                {
                    faults.Add(new OutlineFault("duplicate_id", areEvents ? id : null)
                    {
                        Hint = $"{kind}, id: {Safe(id)} is used twice. Give each one its own id."
                    });
                }
            }
        }

        Unique("Characters", outline.Characters.Select(c => c.Id), false);
        Unique("Places", outline.Places.Select(p => p.Id), false);
        Unique("Objects", outline.Objects.Select(o => o.Id), false);
        Unique("Threads", outline.Threads.Select(t => t.Id), false);
        Unique("Facts", outline.Facts.Select(f => f.Id), false);
        Unique("Events", outline.Events.Select(e => e.Id), true);
    }

    // Rules for what is declared before the first event.
    private static void CheckDeclarations(StoryOutline outline, List<OutlineFault> faults)
    {
        if (outline.Characters.Count(c => c.Role == HeroRole) != 1)
        {
            faults.Add(new OutlineFault("hero_count", null)
            {
                Hint = "Characters, role: exactly one character has the role \"hero\"."
            });
        }

        var characters = outline.Characters.Select(c => c.Id).ToHashSet();
        var places = outline.Places.Select(p => p.Id).ToHashSet();
        var facts = outline.Facts.Select(f => f.Id).ToHashSet();

        if (outline.Characters.SelectMany(c => c.KnowsAtStart).Any(id => !facts.Contains(id)))
        {
            faults.Add(new OutlineFault("unknown_reference", null) { Hint = "Characters, knowsAtStart: must be empty." });
        }

        // Every event takes place somewhere, so no beat could be written.
        if (places.Count == 0)
        {
            faults.Add(new OutlineFault("no_places", null) { Hint = "Places: declare at least one place." });
        }

        foreach (var item in outline.Objects)
        {
            if ((item.OwnerId is null) == (item.PlaceId is null))
            {
                faults.Add(new OutlineFault("object_location", null)
                {
                    Hint = $"Object {Safe(item.Id)}: set exactly one of ownerId and placeId; the other is null."
                });
            }

            if ((item.OwnerId is not null && !characters.Contains(item.OwnerId))
                || (item.PlaceId is not null && !places.Contains(item.PlaceId)))
            {
                faults.Add(new OutlineFault("unknown_reference", null)
                {
                    Hint = $"Object {Safe(item.Id)}: ownerId is null or {OneOf(characters, "character")}; "
                        + $"placeId is null or {OneOf(places, "place")}."
                });
            }
        }
    }

    // Required text is not empty and the only braces are the name token; art has none at all.
    private static void CheckText(StoryOutline outline, List<OutlineFault> faults)
    {
        void Check(string? eventId, bool nameAllowed, string subject, string field, params string[] texts)
        {
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    faults.Add(new OutlineFault("empty_text", eventId)
                    {
                        Hint = $"{subject}, {field}: is empty. Write a short text."
                    });
                    continue;
                }

                var rest = nameAllowed ? text.Replace(NameToken, string.Empty) : text;
                if (rest.AsSpan().IndexOfAny('{', '}') >= 0)
                {
                    var rule = nameAllowed ? "use no braces except in {name}" : "use no braces and do not write the name";
                    faults.Add(new OutlineFault("braces", eventId) { Hint = $"{subject}, {field}: {rule}." });
                }
            }
        }

        Check(null, true, "Story", "title", outline.Title);
        Check(null, true, "Story", "premise", outline.Premise);
        Check(null, true, "Story", "theme", outline.Theme);

        foreach (var character in outline.Characters)
        {
            var subject = $"Character {Safe(character.Id)}";
            Check(null, true, subject, "id", character.Id);
            Check(null, true, subject, "name", character.Name);
            Check(null, true, subject, "role", character.Role);
            Check(null, true, subject, "want", character.Want);
            Check(null, true, subject, "fixedTraits", character.FixedTraits.ToArray());
        }

        foreach (var place in outline.Places)
        {
            var subject = $"Place {Safe(place.Id)}";
            Check(null, true, subject, "id", place.Id);
            Check(null, true, subject, "name", place.Name);
            Check(null, true, subject, "fixedFeatures", place.FixedFeatures.ToArray());
        }

        foreach (var item in outline.Objects)
        {
            var subject = $"Object {Safe(item.Id)}";
            Check(null, true, subject, "id", item.Id);
            Check(null, true, subject, "name", item.Name);
        }

        foreach (var thread in outline.Threads)
        {
            var subject = $"Thread {Safe(thread.Id)}";
            Check(null, true, subject, "id", thread.Id);
            Check(null, true, subject, "question", thread.Question);
        }

        foreach (var fact in outline.Facts)
        {
            var subject = $"Fact {Safe(fact.Id)}";
            Check(null, true, subject, "id", fact.Id);
            Check(null, true, subject, "text", fact.Text);
        }

        foreach (var scene in outline.Events)
        {
            var subject = $"Event {Safe(scene.Id)}";
            Check(scene.Id, true, subject, "id", scene.Id);
            Check(scene.Id, true, subject, "summary", scene.Summary);
            Check(scene.Id, false, subject, "art", scene.Art);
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

            var subject = $"Event {Safe(scene.Id)}";
            void Fault(string code, string hint) =>
                faults.Add(new OutlineFault(code, scene.Id) { Hint = $"{subject}, {hint}" });

            void Known(HashSet<string> ids, string kind, params (string Field, IEnumerable<string?> Ids)[] fields)
            {
                var wrong = fields
                    .Where(f => f.Ids.Any(id => id is not null && !ids.Contains(id)))
                    .Select(f => f.Field)
                    .ToArray();
                if (wrong.Length > 0)
                {
                    Fault("unknown_reference",
                        $"{string.Join(" and ", wrong)}: use only {kind} ids. Allowed: {List(ids, kind)}.");
                }
            }

            // Writing a paragraph looks the place up, so an event cannot be without one.
            if (scene.PlaceId is null)
            {
                Fault("unknown_reference", $"placeId: is missing. Allowed: {List(places, "place")}.");
            }

            var uses = scene.Learns.Concat(scene.Uses).ToArray();
            Known(beats, "beat", ("beatId", [scene.BeatId]));
            Known(places, "place",
                ("placeId", [scene.PlaceId]), ("changes.placeId", scene.Changes.Select(c => c.PlaceId)));
            Known(characters, "character",
                ("presentIds", scene.PresentIds),
                ("learns and uses characterId", uses.Select(u => u.CharacterId)),
                ("changes.ownerId", scene.Changes.Select(c => c.OwnerId)));
            Known(facts, "fact", ("learns and uses factId", uses.Select(u => u.FactId)), ("shows", scene.Shows));
            Known(objects, "object",
                ("usedObjectIds", scene.UsedObjectIds), ("changes.objectId", scene.Changes.Select(c => c.ObjectId)));
            Known(threads, "thread", ("opens", scene.Opens), ("closes", scene.Closes));

            if (uses.Any(u => characters.Contains(u.CharacterId) && !scene.PresentIds.Contains(u.CharacterId)))
            {
                var absent = uses.Select(u => u.CharacterId)
                    .Where(id => characters.Contains(id) && !scene.PresentIds.Contains(id));
                Fault("not_present", $"presentIds: add {List(absent, "character")}, or do not let them learn or use a fact.");
            }

            foreach (var use in scene.Uses.Where(u => characters.Contains(u.CharacterId) && facts.Contains(u.FactId)))
            {
                var knows = before.Known.TryGetValue(use.CharacterId, out var known) && known.Contains(use.FactId);
                if (!knows && !scene.Learns.Contains(use))
                {
                    Fault("fact_unknown",
                        $"uses: {Safe(use.CharacterId)} does not know {Safe(use.FactId)}; add it to learns first.");
                }

                // A clue counts only once the reader has seen it in an earlier event.
                if (clues.Contains(use.FactId) && !before.ReaderFacts.Contains(use.FactId))
                {
                    Fault("clue_not_shown",
                        $"uses: {Safe(use.FactId)} is a clue; an earlier event must list it in shows.");
                }
            }

            foreach (var id in scene.UsedObjectIds)
            {
                if (before.Objects.TryGetValue(id, out var item)
                    && (item.Destroyed
                        || (item.PlaceId != scene.PlaceId
                            && (item.OwnerId is null || !scene.PresentIds.Contains(item.OwnerId)))))
                {
                    Fault("object_unavailable",
                        $"usedObjectIds: {Safe(id)} is not at this place and no present character owns it.");
                }
            }

            if (scene.Changes.Any(c => !c.Destroyed && (c.OwnerId is null) == (c.PlaceId is null)))
            {
                Fault("object_location", "changes: set exactly one of ownerId and placeId, the other is null; "
                    + "both are null only when destroyed is true.");
            }

            // Opened first, so one event may open and close a thread.
            opened.UnionWith(scene.Opens);
            foreach (var id in scene.Closes.Where(threads.Contains))
            {
                var isNew = closed.Add(id);
                if (!isNew || !opened.Contains(id))
                {
                    Fault("thread_order", $"closes: {Safe(id)} was not opened, or is already closed.");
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
            faults.Add(new OutlineFault("thread_open", null)
            {
                Hint = $"closes: the last beat must close the threads {List(left.Select(t => t.Id), "thread")}."
            });
        }
    }

    private static void CheckEventWords(StoryOutline outline, StoryRequest request, List<OutlineFault> faults)
    {
        var (min, max) = ParagraphBand.For(request.AgeGroup, request.Language);

        foreach (var scene in outline.Events.Where(e => e.Words < min || e.Words > 3 * max))
        {
            faults.Add(new OutlineFault("words_out_of_range", scene.Id)
            {
                Hint = $"Event {Safe(scene.Id)}, words: must be {min} to {3 * max}."
            });
        }
    }

    // Each beat stays within 10 % of its share of the target.
    private static void CheckBeatWords(
        StoryOutline outline, StoryRequest request, GenreDefinition genre, int beatsWritten,
        List<OutlineFault> faults)
    {
        var (min, max) = ParagraphBand.For(request.AgeGroup, request.Language);
        long shares = genre.Beats.Sum(b => b.Share);

        foreach (var beat in genre.Beats.Take(beatsWritten))
        {
            long words = outline.Events.Where(e => e.BeatId == beat.Id).Sum(e => e.Words);
            var (lowest, highest) = WordBudget.BeatRange(outline.TargetWords, beat.Share, shares);
            if (words < lowest || words > highest)
            {
                faults.Add(new OutlineFault("beat_words", null)
                {
                    Hint = $"Beat {beat.Id}: the events have {words} words together; they must have "
                        + $"{lowest} to {highest}. Each event has {min} to {3 * max} words."
                });
            }
        }
    }
}

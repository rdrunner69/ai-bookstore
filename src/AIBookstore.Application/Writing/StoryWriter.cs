using System.Diagnostics;
using System.Text.Json;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Writing;

public sealed partial class StoryWriter : IStoryWriter
{
    private const int MaxAttempts = 2;
    private const int MaxInterests = 3;
    private const int MaxHints = 20;
    private const string HeroRole = "hero";

    private readonly IAiClient _ai;
    private readonly IStoryGenreCatalog _catalog;
    private readonly StoryWriterOptions _options;

    public StoryWriter(IAiClient ai, IStoryGenreCatalog catalog, StoryWriterOptions? options = null)
    {
        _ai = ai;
        _catalog = catalog;
        _options = options ?? new StoryWriterOptions();
    }

    public async Task<StoryDraft> CreateOutlineAsync(StoryRequest request, CancellationToken ct = default)
    {
        var genre = Check(request);
        var outline = await SkeletonAsync(request, genre, ct);

        for (var index = 0; index < genre.Beats.Count; index++)
        {
            outline = await BeatAsync(request, genre, outline, index, ct);
        }

        return new StoryDraft(request, outline, [], []);
    }

    // Refuses a request outside the closed choices, before any model call.
    private GenreDefinition Check(StoryRequest request)
    {
        // Throws for an unknown age group or language.
        ParagraphBand.For(request.AgeGroup, request.Language);

        var genre = _catalog.Genres.FirstOrDefault(g => g.Id == request.GenreId)
            ?? throw new ArgumentException("Unknown genre.", nameof(request));
        if (!genre.AgeGroups.Contains(request.AgeGroup))
        {
            throw new ArgumentException("The genre is not offered for this age group.", nameof(request));
        }

        if (!BookSizes.Allowed(request.AgeGroup).Contains(request.PageCount))
        {
            throw new ArgumentException("This page count is not offered for the age group.", nameof(request));
        }

        if (request.InterestIds.Count > MaxInterests || request.InterestIds.Except(_catalog.Interests).Any())
        {
            throw new ArgumentException("Up to three known interests are allowed.", nameof(request));
        }

        return genre;
    }

    private Task<StoryOutline> SkeletonAsync(StoryRequest request, GenreDefinition genre, CancellationToken ct)
    {
        var target = WordBudget.Target(request.AgeGroup, request.PageCount, request.Language);

        return AskAsync<Skeleton>(
            "skeleton",
            StoryPrompts.Skeleton(request),
            new { request.Language, genre = genre.Guidance, interests = request.InterestIds },
            StoryPrompts.SkeletonSchema,
            skeleton =>
            {
                var outline = OutlineNormaliser.Declarations(skeleton.ToOutline(target));
                return (outline, OutlineValidator.ValidatePartial(outline, request, genre, beatsWritten: 0));
            },
            ct);
    }

    private Task<StoryOutline> BeatAsync(
        StoryRequest request, GenreDefinition genre, StoryOutline outline, int index, CancellationToken ct)
    {
        var beat = genre.Beats[index];

        var budget = outline.TargetWords * beat.Share / genre.Beats.Sum(b => b.Share);
        var plan = PlanThreads(outline, request, genre, index);

        return AskAsync<BeatReply>(
            "beat",
            StoryPrompts.Beat(request, budget),
            BeatData(outline, genre, beat, budget, plan),
            BeatSchema(outline),
            reply =>
            {
                var extended = OutlineNormaliser.Beat(
                    Append(outline, beat, reply, plan), request, genre, beat, outline.Events.Count);
                return (extended, OutlineValidator.ValidatePartial(extended, request, genre, index + 1));
            },
            ct);
    }

    // One call and at most one retry that names the faults. Transport errors and cancellation propagate.
    private async Task<StoryOutline> AskAsync<TReply>(
        string stage,
        string instruction,
        object data,
        string schema,
        Func<TReply, (StoryOutline Outline, IReadOnlyList<OutlineFault> Faults)> apply,
        CancellationToken ct) where TReply : class
    {
        var json = JsonSerializer.Serialize(data, ReplyReader.Json);
        var prompt = instruction;
        var faults = string.Empty;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var timer = Stopwatch.StartNew();
            var text = await _ai.CompleteJsonAtAsync(prompt, json, schema, Temperature, ct);
            var duration = timer.Elapsed;

            faults = "unreadable_reply";
            var hints = string.Empty;
            if (ReplyReader.Read<TReply>(text) is { } reply)
            {
                var result = apply(reply);
                if (result.Faults.Count == 0)
                {
                    Report(stage, attempt, null, duration);
                    return result.Outline;
                }

                faults = string.Join(", ", result.Faults
                    .Select(f => f.EventId is null ? f.Code : $"{f.Code} ({f.EventId})")
                    .Distinct());
                hints = string.Concat(result.Faults
                    .Where(f => f.Hint is not null)
                    .Select(f => $"\n{f.Hint}")
                    .Distinct()
                    .Take(MaxHints));
            }

            Report(stage, attempt, faults, duration);
            prompt = $"{instruction}\nThe previous reply was rejected. Correct these faults: {faults}{hints}";
        }

        throw new StoryWritingException(faults, stage);
    }

    private double Temperature => _ai.AcceptsTemperature ? _options.CreativeTemperature : 0;

    private void Report(string stage, int attempt, string? reason, TimeSpan duration) =>
        _options.AttemptFinished?.Invoke(new StoryAttempt(stage, attempt, reason, duration));

    // The state comes from the outline so far, never from what the model says.
    private static object BeatData(
        StoryOutline outline, GenreDefinition genre, GenreBeat beat, int budget, ThreadPlan plan)
    {
        var state = KnowledgeState.Before(outline, outline.Events.Count);

        return new
        {
            outline.Title,
            outline.Premise,
            outline.Theme,
            outline.Characters,
            outline.Places,
            outline.Objects,
            outline.Threads,
            outline.Facts,
            known = state.Known,
            readerFacts = state.ReaderFacts,
            objectState = state.Objects,
            objectsAtPlace = ObjectsBy(state, o => o.PlaceId),
            objectsCarried = ObjectsBy(state, o => o.OwnerId),
            openThreads = state.OpenThreads,
            threadsToOpen = plan.Open,
            threadsToClose = plan.Close,
            earlierEvents = outline.Events.Select(e => new { e.Id, e.Summary }),
            beat = beat.Id,
            guidance = beat.Guidance,
            words = budget,
            lastBeat = beat == genre.Beats[^1]
        };
    }

    // Code assigns the threads, the beat id, the event ids, which are printed, and a new fact id wherever the reply
    // repeats one.
    private static StoryOutline Append(StoryOutline outline, GenreBeat beat, BeatReply reply, ThreadPlan plan)
    {
        var factIds = outline.Facts.Select(f => f.Id).ToHashSet();
        var renamed = new Dictionary<string, string>();
        var facts = new List<Fact>();

        foreach (var fact in reply.Facts.Where(f => !outline.Facts.Contains(f)))
        {
            var id = Unused(factIds, fact.Id, "f");
            if (id != fact.Id && outline.Facts.Any(f => f.Id == fact.Id))
            {
                renamed[fact.Id] = id;
            }

            facts.Add(fact with { Id = id });
        }

        string Renamed(string id) => renamed.GetValueOrDefault(id, id);
        KnowledgeUse[] Remap(IEnumerable<KnowledgeUse> uses) =>
            uses.Select(u => u with { FactId = Renamed(u.FactId) }).ToArray();

        var events = reply.Events.Select((e, index) => e with
        {
            Id = $"e{outline.Events.Count + index + 1}",
            BeatId = beat.Id,
            Learns = Remap(e.Learns),
            Uses = Remap(e.Uses),
            Shows = e.Shows.Select(Renamed).ToArray()
        }).ToArray();

        return outline with
        {
            Facts = [.. outline.Facts, .. facts],
            Events = [.. outline.Events, .. Threaded(events, plan)]
        };
    }

    // Keeps the wanted id if it is free, otherwise takes the next free number. Marks it as taken.
    private static string Unused(HashSet<string> taken, string wanted, string prefix)
    {
        if (!string.IsNullOrWhiteSpace(wanted) && taken.Add(wanted))
        {
            return wanted;
        }

        var number = 1;
        while (!taken.Add($"{prefix}{number}"))
        {
            number++;
        }

        return $"{prefix}{number}";
    }

    private sealed record Skeleton(
        string Title,
        string Premise,
        string Theme,
        IReadOnlyList<Character> Characters,
        IReadOnlyList<Place> Places,
        IReadOnlyList<StoryObject> Objects,
        IReadOnlyList<StoryThread> Threads)
    {
        // The hero's name is owned by code. Nobody knows a fact yet: facts arrive with the beats.
        public StoryOutline ToOutline(int targetWords) => new(
            Title, Premise, Theme, targetWords,
            Characters
                .Select(c => c with { Name = c.Role == HeroRole ? "{name}" : c.Name, KnowsAtStart = [] })
                .ToArray(),
            Places, Objects, Threads, [], []);
    }

    private sealed record BeatReply(IReadOnlyList<StoryEvent> Events, IReadOnlyList<Fact> Facts);
}

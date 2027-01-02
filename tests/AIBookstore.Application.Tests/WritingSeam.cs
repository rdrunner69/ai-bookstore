using System.Collections;
using System.Reflection;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

// #65 slice 3b: the types of AIBookstore.Application.Writing do not exist yet, so they are built
// and read by name. A missing one fails an assertion instead of breaking the build.
internal sealed record Person(string Id, string Role, string[] KnowsAtStart, string Name = "Friend");
internal sealed record Thing(string Id, string? OwnerId, string? PlaceId);
internal sealed record Line(string Id, bool MayStayOpen = false);
internal sealed record Info(string Id, bool IsClue = false);
internal sealed record Change(string ObjectId, string? OwnerId, string? PlaceId, bool Destroyed = false);

internal sealed record Scene(string Id, string BeatId)
{
    public string Summary { get; init; } = "Something happens.";
    public string PlaceId { get; init; } = "p1";
    public string[] Present { get; init; } = ["hero", "friend"];
    public int Words { get; init; } = 100;
    public string Art { get; init; } = "a garden path";
    public (string Who, string Fact)[] Learns { get; init; } = [];
    public (string Who, string Fact)[] Uses { get; init; } = [];
    public string[] Shows { get; init; } = [];
    public string[] Objects { get; init; } = [];
    public Change[] Changes { get; init; } = [];
    public string[] Opens { get; init; } = [];
    public string[] Closes { get; init; } = [];
}

// A small consistent story: two beats of two events, one clue, one object, one thread.
internal sealed class Sample
{
    public string Language = "en";
    public string AgeGroup = "class1-4";
    public string Title = "The Lantern";
    public int TargetWords = 400;
    public int[] Shares = [50, 50];

    public List<Person> People =
    [
        new("hero", "hero", [], "{name}"),
        new("friend", "friend", [])
    ];
    public List<Thing> Things = [new("key", null, "p1")];
    public List<Line> Threads = [new("t1")];
    public List<Info> Facts = [new("f1", IsClue: true)];
    public List<Scene> Events =
    [
        new("e1", "b1") { Learns = [("hero", "f1")], Shows = ["f1"], Opens = ["t1"] },
        new("e2", "b1")
        {
            Uses = [("hero", "f1")], Objects = ["key"], Changes = [new("key", "hero", null)]
        },
        new("e3", "b2") { PlaceId = "p2", Present = ["hero"], Objects = ["key"] },
        new("e4", "b2") { PlaceId = "p2", Closes = ["t1"] }
    ];

    public void Edit(string eventId, Func<Scene, Scene> edit)
    {
        var at = Events.FindIndex(e => e.Id == eventId);
        Events[at] = edit(Events[at]);
    }

    public object Outline() => WritingSeam.Make("StoryOutline",
        ("Title", Title), ("Premise", "A lantern is lost."), ("Theme", "friendship"),
        ("TargetWords", TargetWords),
        ("Characters", People.Select(p => WritingSeam.Make("Character",
            ("Id", p.Id), ("Name", p.Name), ("Role", p.Role), ("Want", "to help"),
            ("FixedTraits", new[] { "kind" }), ("KnowsAtStart", p.KnowsAtStart)))),
        ("Places", new[] { "p1", "p2" }.Select(id => WritingSeam.Make("Place",
            ("Id", id), ("Name", "Place " + id), ("FixedFeatures", new[] { "a tree" })))),
        ("Objects", Things.Select(o => WritingSeam.Make("StoryObject",
            ("Id", o.Id), ("Name", o.Id), ("OwnerId", o.OwnerId), ("PlaceId", o.PlaceId)))),
        ("Threads", Threads.Select(t => WritingSeam.Make("StoryThread",
            ("Id", t.Id), ("Question", "Will it be found?"), ("MayStayOpen", t.MayStayOpen)))),
        ("Facts", Facts.Select(f => WritingSeam.Make("Fact",
            ("Id", f.Id), ("Text", "Fact " + f.Id), ("IsTrue", true), ("IsClue", f.IsClue)))),
        ("Events", Events.Select(Event)));

    private static object Event(Scene s) => WritingSeam.Make("StoryEvent",
        ("Id", s.Id), ("BeatId", s.BeatId), ("Summary", s.Summary), ("PlaceId", s.PlaceId),
        ("PresentIds", s.Present), ("Words", s.Words), ("Art", s.Art),
        ("Learns", s.Learns.Select(Use)), ("Uses", s.Uses.Select(Use)),
        ("Shows", s.Shows), ("UsedObjectIds", s.Objects),
        ("Changes", s.Changes.Select(c => WritingSeam.Make("ObjectChange",
            ("ObjectId", c.ObjectId), ("OwnerId", c.OwnerId), ("PlaceId", c.PlaceId),
            ("Destroyed", c.Destroyed)))),
        ("Opens", s.Opens), ("Closes", s.Closes));

    private static object Use((string Who, string Fact) use) =>
        WritingSeam.Make("KnowledgeUse", ("CharacterId", use.Who), ("FactId", use.Fact));

    private object Request() => WritingSeam.Make("StoryRequest",
        ("Language", Language), ("AgeGroup", AgeGroup), ("GenreId", "test"), ("PageCount", 32),
        ("InterestIds", Array.Empty<string>()));

    private object Genre() => WritingSeam.Make("GenreDefinition",
        ("Id", "test"), ("AgeGroups", new[] { AgeGroup }),
        ("Beats", Shares.Select((share, i) => WritingSeam.Make("GenreBeat",
            ("Id", $"b{i + 1}"), ("Share", share), ("Guidance", "Go on.")))),
        ("Guidance", "A test genre."));

    // OutlineValidator.Validate(outline, request, genre) as (Code, EventId) pairs.
    public (string Code, string? EventId)[] Faults()
    {
        var result = WritingSeam.Static("OutlineValidator", "Validate", Outline(), Request(), Genre());
        return ((IEnumerable)result).Cast<object>()
            .Select(f => ((string)WritingSeam.Get(f, "Code")!, (string?)WritingSeam.Get(f, "EventId")))
            .Distinct()
            .ToArray();
    }

    // KnowledgeState.Before(outline, eventIndex): the state before the event at that index.
    public State Before(int eventIndex) =>
        new(WritingSeam.Static("KnowledgeState", "Before", Outline(), eventIndex));
}

internal sealed class State(object state)
{
    public string[] Known(string characterId) =>
        Lookup("Known", characterId) is IEnumerable facts ? facts.Cast<string>().Order().ToArray() : [];

    public string[] ReaderFacts => Strings("ReaderFacts");

    public string[] OpenThreads => Strings("OpenThreads");

    public (string? OwnerId, string? PlaceId, bool Destroyed) Object(string objectId)
    {
        var at = Lookup("Objects", objectId);
        Assert.True(at is not null, $"Object {objectId} is not tracked");
        return ((string?)WritingSeam.Get(at!, "OwnerId"), (string?)WritingSeam.Get(at!, "PlaceId"),
            (bool)WritingSeam.Get(at!, "Destroyed")!);
    }

    private string[] Strings(string property) =>
        ((IEnumerable)WritingSeam.Get(state, property)!).Cast<string>().Order().ToArray();

    private object? Lookup(string property, string key) =>
        ((IEnumerable)WritingSeam.Get(state, property)!).Cast<object>()
            .Where(pair => (string)WritingSeam.Get(pair, "Key")! == key)
            .Select(pair => WritingSeam.Get(pair, "Value"))
            .SingleOrDefault();
}

internal static class WritingSeam
{
    private const string Namespace = "AIBookstore.Application.Writing";

    public static Type Type(string name)
    {
        var type = typeof(StoryParser).Assembly.GetType($"{Namespace}.{name}");
        Assert.True(type is { IsPublic: true }, $"Missing seam: public type {Namespace}.{name}");
        return type!;
    }

    // Calls the public constructor whose parameter names match the given values.
    public static object Make(string name, params (string Name, object? Value)[] values)
    {
        var type = Type(name);
        var constructor = type.GetConstructors().FirstOrDefault(c =>
            c.GetParameters().Select(p => p.Name!).Order()
                .SequenceEqual(values.Select(v => v.Name).Order()));
        Assert.True(constructor is not null,
            $"Missing seam: {name}({string.Join(", ", values.Select(v => v.Name))})");
        var args = constructor!.GetParameters()
            .Select(p => Convert(values.Single(v => v.Name == p.Name).Value, p.ParameterType))
            .ToArray();
        return constructor.Invoke(args);
    }

    public static object Static(string typeName, string method, params object[] args)
    {
        var info = Type(typeName).GetMethod(method, BindingFlags.Public | BindingFlags.Static);
        Assert.True(info is not null, $"Missing seam: static {typeName}.{method}");
        return info!.Invoke(null, args)!;
    }

    public static object? Get(object target, string property)
    {
        var info = target.GetType().GetProperty(property);
        Assert.True(info is not null, $"Missing seam: {target.GetType().Name}.{property}");
        return info!.GetValue(target);
    }

    // Sequences become arrays of the element type the constructor asks for.
    private static object? Convert(object? value, Type target)
    {
        if (value is null || target.IsInstanceOfType(value)) return value;
        var items = ((IEnumerable)value).Cast<object>().ToArray();
        var array = Array.CreateInstance(target.GetGenericArguments()[0], items.Length);
        items.CopyTo(array, 0);
        return array;
    }
}

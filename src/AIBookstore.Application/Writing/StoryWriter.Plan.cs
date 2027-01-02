using System.Text.Json.Nodes;

namespace AIBookstore.Application.Writing;

// What code decides or supplies for a beat, so that the model does not have to keep it straight.
public sealed partial class StoryWriter
{
    private sealed record ThreadPlan(IReadOnlyList<StoryThread> Open, IReadOnlyList<StoryThread> Close);

    // The first beat raises every thread and the last one answers them. The oldest group keeps
    // the first thread marked for an open ending unanswered, if that still leaves one to answer.
    private static ThreadPlan PlanThreads(
        StoryOutline outline, StoryRequest request, GenreDefinition genre, int beatIndex)
    {
        var left = request.AgeGroup == OutlineValidator.OpenEndingAgeGroup && outline.Threads.Count > 1
            ? outline.Threads.FirstOrDefault(t => t.MayStayOpen)
            : null;

        return new ThreadPlan(
            beatIndex == 0 ? outline.Threads : [],
            beatIndex == genre.Beats.Count - 1 ? outline.Threads.Where(t => t != left).ToArray() : []);
    }

    // Opened in the beat's first event, closed in its last.
    private static StoryEvent[] Threaded(StoryEvent[] events, ThreadPlan plan) =>
        events.Select((scene, index) => scene with
        {
            Opens = index == 0 ? plan.Open.Select(t => t.Id).ToArray() : [],
            Closes = index == events.Length - 1 ? plan.Close.Select(t => t.Id).ToArray() : []
        }).ToArray();

    // The objects that can be used, by where they are or who carries them.
    private static Dictionary<string, string[]> ObjectsBy(KnowledgeState state, Func<ObjectState, string?> holder) =>
        state.Objects
            .Where(pair => !pair.Value.Destroyed && holder(pair.Value) is not null)
            .GroupBy(pair => holder(pair.Value)!, pair => pair.Key)
            .ToDictionary(group => group.Key, group => group.ToArray());

    // The beat schema, with every reference to a declared thing limited to the declared ids.
    private static string BeatSchema(StoryOutline outline)
    {
        var characters = outline.Characters.Select(c => c.Id).ToArray();
        var places = outline.Places.Select(p => p.Id).ToArray();
        var objects = outline.Objects.Select(o => o.Id).ToArray();

        var schema = JsonNode.Parse(StoryPrompts.BeatSchema)!;
        var scene = schema["properties"]!["events"]!["items"]!["properties"]!;
        var change = scene["changes"]!["items"]!["properties"]!;

        Limit(scene["placeId"]!, places);
        Limit(scene["presentIds"]!["items"]!, characters);
        Limit(scene["learns"]!["items"]!["properties"]!["characterId"]!, characters);
        Limit(scene["uses"]!["items"]!["properties"]!["characterId"]!, characters);
        Limit(change["ownerId"]!, characters, orNull: true);
        Limit(change["placeId"]!, places, orNull: true);

        if (objects.Length > 0)
        {
            Limit(scene["usedObjectIds"]!["items"]!, objects);
            Limit(change["objectId"]!, objects);
        }
        else
        {
            scene["usedObjectIds"]!["maxItems"] = 0;
            scene["changes"]!["maxItems"] = 0;
        }

        return schema.ToJsonString();
    }

    private static void Limit(JsonNode field, string[] ids, bool orNull = false)
    {
        var allowed = new JsonArray(ids.Select(id => (JsonNode?)id).ToArray());
        if (orNull)
        {
            allowed.Add(null);
        }

        field["enum"] = allowed;
    }
}

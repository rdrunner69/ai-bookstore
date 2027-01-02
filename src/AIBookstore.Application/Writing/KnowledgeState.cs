namespace AIBookstore.Application.Writing;

public sealed record ObjectState(string? OwnerId, string? PlaceId, bool Destroyed);

// The state before one event, replayed from the outline and never stored.
public sealed record KnowledgeState(
    IReadOnlyDictionary<string, IReadOnlySet<string>> Known,
    IReadOnlySet<string> ReaderFacts,
    IReadOnlyDictionary<string, ObjectState> Objects,
    IReadOnlySet<string> OpenThreads)
{
    // Tolerates duplicate ids and unknown references, so the validator can use it on a bad outline.
    public static KnowledgeState Before(StoryOutline outline, int eventIndex)
    {
        var known = new Dictionary<string, HashSet<string>>();
        var reader = new HashSet<string>();
        var objects = new Dictionary<string, ObjectState>();
        var open = new HashSet<string>();

        HashSet<string> Of(string characterId)
        {
            if (!known.TryGetValue(characterId, out var facts))
            {
                known[characterId] = facts = new HashSet<string>();
            }

            return facts;
        }

        foreach (var character in outline.Characters)
        {
            Of(character.Id).UnionWith(character.KnowsAtStart);
        }

        foreach (var item in outline.Objects)
        {
            objects[item.Id] = new ObjectState(item.OwnerId, item.PlaceId, false);
        }

        foreach (var scene in outline.Events.Take(eventIndex))
        {
            foreach (var learn in scene.Learns)
            {
                Of(learn.CharacterId).Add(learn.FactId);
                reader.Add(learn.FactId);
            }

            reader.UnionWith(scene.Shows);

            foreach (var change in scene.Changes)
            {
                objects[change.ObjectId] = new ObjectState(change.OwnerId, change.PlaceId, change.Destroyed);
            }

            open.UnionWith(scene.Opens);
            open.ExceptWith(scene.Closes);
        }

        return new KnowledgeState(
            known.ToDictionary(pair => pair.Key, pair => (IReadOnlySet<string>)pair.Value),
            reader,
            objects,
            open);
    }
}

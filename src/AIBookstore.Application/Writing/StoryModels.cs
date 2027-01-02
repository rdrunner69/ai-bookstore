using AIBookstore.Application.Books;

namespace AIBookstore.Application.Writing;

// Every value is a closed choice: no name and no free text ever reaches the model.
public sealed record StoryRequest(
    string Language,
    string AgeGroup,
    string GenreId,
    int PageCount,
    IReadOnlyList<string> InterestIds);

public sealed record GenreDefinition(
    string Id,
    IReadOnlyList<string> AgeGroups,
    IReadOnlyList<GenreBeat> Beats,
    string Guidance);

public sealed record GenreBeat(string Id, int Share, string Guidance);

public sealed record StoryOutline(
    string Title,
    string Premise,
    string Theme,
    int TargetWords,
    IReadOnlyList<Character> Characters,
    IReadOnlyList<Place> Places,
    IReadOnlyList<StoryObject> Objects,
    IReadOnlyList<StoryThread> Threads,
    IReadOnlyList<Fact> Facts,
    IReadOnlyList<StoryEvent> Events);

public sealed record Character(
    string Id,
    string Name,
    string Role,
    string Want,
    IReadOnlyList<string> FixedTraits,
    IReadOnlyList<string> KnowsAtStart);

public sealed record Place(string Id, string Name, IReadOnlyList<string> FixedFeatures);

// Exactly one of OwnerId and PlaceId is set.
public sealed record StoryObject(string Id, string Name, string? OwnerId, string? PlaceId);

public sealed record StoryThread(string Id, string Question, bool MayStayOpen);

public sealed record Fact(string Id, string Text, bool IsTrue, bool IsClue);

public sealed record StoryEvent(
    string Id,
    string BeatId,
    string Summary,
    string PlaceId,
    IReadOnlyList<string> PresentIds,
    int Words,
    string Art,
    IReadOnlyList<KnowledgeUse> Learns,
    IReadOnlyList<KnowledgeUse> Uses,
    IReadOnlyList<string> Shows,
    IReadOnlyList<string> UsedObjectIds,
    IReadOnlyList<ObjectChange> Changes,
    IReadOnlyList<string> Opens,
    IReadOnlyList<string> Closes);

public sealed record KnowledgeUse(string CharacterId, string FactId);

public sealed record ObjectChange(string ObjectId, string? OwnerId, string? PlaceId, bool Destroyed);

// Design section 5: the finished story plus its book plan and any warnings.
public sealed record WrittenStory(string FileText, BookPlan Plan, IReadOnlyList<StoryWarning> Warnings);

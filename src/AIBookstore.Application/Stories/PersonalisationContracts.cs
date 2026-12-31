namespace AIBookstore.Application.Stories;

public enum ChildWording
{
    Boy,
    Girl,
    Neutral
}

public sealed record BookRequest(string StoryId, ChildName Name, ChildWording Wording);

public sealed class NotPersonalisableException : Exception
{
    public NotPersonalisableException()
        : base("Story is not a template.")
    {
    }
}

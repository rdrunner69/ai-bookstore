namespace AIBookstore.Application.Stories;

public sealed record ArtNoteResult(string Text, string ArtNote);

public static class ArtNote
{
    public static ArtNoteResult Extract(string pageText)
    {
        return new ArtNoteResult(string.Empty, string.Empty);
    }
}

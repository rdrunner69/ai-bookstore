namespace AIBookstore.Infrastructure.Stories;

/// <summary>Writes story variants beside the library; the library itself is never written to.</summary>
public sealed class StoryVariantWriter
{
    public StoryVariantWriter(string libraryPath, string variantPath)
    {
    }

    public bool IsReviewed(string storyId, string language) => false;

    public Task WriteAsync(string storyId, string language, string text, CancellationToken ct = default) =>
        throw new NotImplementedException();
}

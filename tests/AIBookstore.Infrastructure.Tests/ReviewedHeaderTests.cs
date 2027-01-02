using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Stories;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>#61 review: what the parser calls reviewed is never overwritten or deleted.</summary>
public sealed class ReviewedHeaderTests : IDisposable
{
    private const string Id = "preschool/fox";

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aibookstore-reviewed-");

    public void Dispose() => _root.Delete(recursive: true);

    [Theory]
    [InlineData("TRANSLATION: reviewed")]
    [InlineData("TRANSLATION:reviewed")]
    [InlineData("TRANSLATION:   reviewed  ")]
    [InlineData("TRANSLATION:\treviewed")]
    public async Task WriteAsyncAndDelete_ReviewedToTheParser_LeaveTheFile(string header)
    {
        var variants = Path.Combine(_root.FullName, "variants");
        var path = Path.Combine(variants, "de", "preschool", "fox.txt");
        var text = $"TITLE: Der Fuchs\nAGE: preschool\nLANGUAGE: de\n{header}\n---\nDer Fuchs lief.\n";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        var writer = new StoryVariantWriter(Path.Combine(_root.FullName, "library"), variants);

        Assert.True(StoryParser.Parse(text).IsReviewed);
        Assert.False(await writer.WriteAsync(Id, "de", "new"));
        Assert.False(writer.Delete(Id, "de"));
        Assert.Equal(text, File.ReadAllText(path));
    }
}

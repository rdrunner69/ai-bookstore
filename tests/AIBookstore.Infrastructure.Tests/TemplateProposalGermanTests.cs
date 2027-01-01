using AIBookstore.Application.Stories;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>#56 order design section 6: German drafts get the German name token rules.</summary>
public sealed class TemplateProposalGermanTests : IDisposable
{
    private readonly TemplateSite _site = new();

    public void Dispose() => _site.Dispose();

    private void Arrange(string header, string body)
    {
        _site.Write(body);
        File.WriteAllText(_site.SourceFile, $"TITLE: Der Hut\nAGE: class1-4\n{header}---\n{body}");
        _site.Ai.Respond = _ => Edit.Json(new Edit("Hans", "{name}"));
    }

    [Theory]
    [InlineData("LANG: de\n", "Hans\u2019 Hut ist rot.")]
    [InlineData("LANGUAGE: de\n", "Hans\u2019 Hut ist rot.")]
    [InlineData("", "Hans\u2019 Hut ist rot und der Ball ist nicht eine Kugel.")]
    public async Task ProposeAsync_GermanApostropheAfterName_IsRefused(string header, string body)
    {
        Arrange(header, body);

        var error = await Assert.ThrowsAsync<StoryFormatException>(() => _site.Propose("Hans"));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
        Assert.False(File.Exists(_site.DraftFile));
    }

    [Theory]
    [InlineData("LANG: de\n")]
    [InlineData("")]
    public async Task ProposeAsync_GermanStory_WritesADraftThatParsesAsGerman(string header)
    {
        Arrange(header, "Hans ist hier und der Ball ist nicht eine Kugel.");

        await _site.Propose("Hans");

        Assert.Equal("de", StoryParser.Parse(File.ReadAllText(_site.DraftFile)).Language);
    }
}

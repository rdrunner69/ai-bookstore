namespace AIBookstore.Infrastructure.Tests;

// #52: what the editor must look at (design test 45), and what the logs may hold.
public sealed class TemplateProposalWarningTests : IDisposable
{
    private readonly TemplateSite _site = new();

    public void Dispose() => _site.Dispose();

    private async Task<string[]> Warnings(string body, string language, params Edit[] edits)
    {
        _site.Write(body, language);
        _site.Ai.Respond = _ => Edit.Json(edits);
        return TemplateSite.WarningCodes(await _site.Accepted());
    }

    // T21
    [Fact]
    public async Task ProposeAsync_EverythingReplaced_HasNoWarnings()
    {
        var codes = await Warnings("Lena ran home. She smiled.", "en",
            new("Lena", "{name}"), new("She", "{He|She|They}", "She smiled"));

        Assert.Empty(codes);
    }

    // T22
    [Fact]
    public async Task ProposeAsync_NameLeftOver_WarnsAndLeavesIt()
    {
        var codes = await Warnings("Lena ran.\n[art: Lena asleep]\nThen Lena slept.", "en",
            new Edit("Lena", "{name}"));

        Assert.Contains("NameLeft", codes);
        var draft = File.ReadAllText(_site.DraftFile);
        Assert.Contains("[art: Lena asleep]", draft);
        Assert.EndsWith("Then {name} slept.", draft);
    }

    // T23
    [Fact]
    public async Task ProposeAsync_EnglishPronounLeftOver_Warns()
    {
        var codes = await Warnings("Lena ran home. She lost her hat.", "en",
            new("Lena", "{name}"), new("She", "{He|She|They}", "She lost"));

        Assert.Contains("GenderedWordLeft", codes);
        Assert.DoesNotContain("GermanNeutralForm", codes);
    }

    // T24: German has no neutral pronoun, and agreement spreads to other words.
    [Fact]
    public async Task ProposeAsync_GermanPronounTokens_WarnAboutNeutralFormAndAgreement()
    {
        var codes = await Warnings("Lena nahm ihre Laterne. Sie lachte.", "de",
            new("Lena", "{name}"), new("Sie", "{Er|Sie|Sie}", "Sie lachte"));

        Assert.Contains("GermanNeutralForm", codes);
        Assert.Contains("GenderedWordLeft", codes);
    }

    // T25: "Lenas" cannot be built from {name}; the editor must handle it.
    [Fact]
    public async Task ProposeAsync_GermanGenitive_WarnsAndLeavesTheWord()
    {
        var codes = await Warnings("Lena rief. Lenas Hut flog davon.", "de", new Edit("Lena", "{name}"));

        Assert.Contains("GenitiveName", codes);
        Assert.Contains("Lenas Hut", File.ReadAllText(_site.DraftFile));
    }

    // T26: a neuter noun for the hero pulls "es" along with it.
    [Fact]
    public async Task ProposeAsync_GermanNeuterHeroine_Warns()
    {
        var codes = await Warnings("Lena war ein mutiges M\u00e4dchen. Es lachte.", "de",
            new Edit("Lena", "{name}"));

        Assert.Contains("NeuterReference", codes);
    }

    private string Logged() => string.Join("\n", _site.Sink.Events.Select(e =>
        e.RenderMessage() + string.Join(";", e.Properties.Values) + e.Exception));

    private void AssertNothingPrivateIn(string text)
    {
        Assert.DoesNotContain("Zyxandra", text);
        Assert.DoesNotContain("quillfeather", text);
        Assert.DoesNotContain("Vexholm", text);
    }

    // T27: Debug mode; success.
    [Fact]
    public async Task ProposeAsync_Success_LogsNoStoryTextOrNames()
    {
        _site.Write("Zyxandra found a quillfeather in Vexholm.");
        _site.Ai.Respond = _ => Edit.Json(new Edit("Zyxandra", "{name}"));

        await _site.Accepted("Zyxandra");

        Assert.True(File.Exists(_site.DraftFile));
        AssertNothingPrivateIn(Logged());
    }

    // T28: a refused answer must not be echoed into logs or exception text.
    [Fact]
    public async Task ProposeAsync_Rejected_KeepsTextOutOfLogsAndException()
    {
        _site.Write("Zyxandra found a quillfeather in Vexholm.");
        _site.Ai.Respond = _ => "{\"edits\": quillfeather Zyxandra Vexholm";

        var error = await Record.ExceptionAsync(() => _site.Propose("Zyxandra"));

        Assert.NotNull(error);
        Assert.Equal("TemplateProposalException", error!.GetType().Name);
        AssertNothingPrivateIn(error.ToString());
        AssertNothingPrivateIn(Logged());
    }
}

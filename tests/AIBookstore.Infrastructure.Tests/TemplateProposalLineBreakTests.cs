using System.Collections;
using System.Text;

namespace AIBookstore.Infrastructure.Tests;

// #52: story lines are hard-wrapped, so a context may run across one line break (read as a space).
public sealed class TemplateProposalLineBreakTests : IDisposable
{
    private static readonly Edit Name = new("Lena", "{name}");

    private readonly TemplateSite _site = new();

    public void Dispose() => _site.Dispose();

    private async Task<object> Propose(string body, Edit wording)
    {
        _site.Write(body);
        _site.Ai.Respond = _ => Edit.Json(Name, wording);
        return await _site.Accepted();
    }

    private void AssertDraft(string expected) =>
        Assert.Equal(Encoding.UTF8.GetBytes(expected), TemplateSite.BodyBytes(_site.DraftFile));

    private static string[] Reasons(object proposal) =>
        ((IEnumerable)Seam.Get(proposal, "Skipped")!)
            .Cast<object>()
            .Select(s => Seam.Get(s, "Reason")!.ToString()!)
            .ToArray();

    // T45: before and after the break, LF and CRLF; the break itself is kept byte for byte.
    [Theory]
    [InlineData("Lena sat. Then she\nran home.", "Lena sat. Then {he|she|they}\nran home.")]
    [InlineData("Lena sat. Then she\r\nran home.", "Lena sat. Then {he|she|they}\r\nran home.")]
    [InlineData("Lena sat. Then\nshe ran home.", "Lena sat. Then\n{he|she|they} ran home.")]
    [InlineData("Lena sat. Then\r\nshe ran home.", "Lena sat. Then\r\n{he|she|they} ran home.")]
    public async Task ProposeAsync_ContextAcrossOneLineBreak_ReplacesTheWord(string body, string expected)
    {
        var proposal = await Propose(body, new("she", "{he|she|they}", "Then she ran home"));

        AssertDraft(expected.Replace("Lena", "{name}"));
        Assert.Empty(Reasons(proposal));
    }

    // T46: "occurrence" counts through the break.
    [Fact]
    public async Task ProposeAsync_OccurrenceAfterLineBreak_ChangesThatWordOnly()
    {
        await Propose("Lena said she knew\r\nshe could.", new("she", "{he|she|they}", "she knew she could", 2));

        AssertDraft("{name} said she knew\r\n{he|she|they} could.");
    }

    // T47: a context copied with its own single line break still matches.
    [Fact]
    public async Task ProposeAsync_ContextWithOneNewline_StillMatches()
    {
        await Propose("Lena sat. Then she\nran home.", new("she", "{he|she|they}", "Then she\nran home"));

        AssertDraft("{name} sat. Then {he|she|they}\nran home.");
    }

    // T48: never across a blank line, an art note or a heading, and never across two breaks.
    [Theory]
    [InlineData("Then she ran\n\nhome.", "she ran home")]
    [InlineData("Then she ran\n\nhome.", "she ran  home")]
    [InlineData("Then she ran\n\nhome.", "she ran\n\nhome")]
    [InlineData("Then she ran\r\n\r\nhome.", "she ran  home")]
    [InlineData("Then she ran\n \t\nhome.", "she ran home")]
    [InlineData("Then she ran\n[art: a road]\nhome.", "she ran home")]
    [InlineData("Then she ran\n12.\nhome.", "she ran home")]
    [InlineData("Then she ran\nCHAPTER II\nhome.", "she ran home")]
    [InlineData("Then she\nran\nhome.", "she ran home")]
    public async Task ProposeAsync_ContextAcrossABarrier_IsSkipped(string rest, string context)
    {
        var body = "Lena sat.\n" + rest;

        var proposal = await Propose(body, new("she", "{he|she|they}", context));

        AssertDraft(body.Replace("Lena", "{name}"));
        Assert.Equal(["ContextNotFound"], Reasons(proposal));
    }

    // T49: a wrapped copy counts as a second match.
    [Fact]
    public async Task ProposeAsync_ContextOnOneLineAndWrapped_IsAmbiguous()
    {
        const string body = "Lena sat. Then she ran home. Later she ran\nhome.";

        var proposal = await Propose(body, new("she", "{he|she|they}", "she ran home"));

        AssertDraft(body.Replace("Lena", "{name}"));
        Assert.Equal(["AmbiguousContext"], Reasons(proposal));
    }

    // T50: the replaced words themselves must stand on one line, so no line break is ever lost.
    [Fact]
    public async Task ProposeAsync_OriginalSplitByLineBreak_IsSkippedAndBreakKept()
    {
        const string body = "Lena said he\nwas away.";

        var proposal = await Propose(body, new("he was", "{he was|she was|they were}", "said he was away"));

        AssertDraft("{name} said he\nwas away.");
        Assert.Equal(["OriginalNotInContext"], Reasons(proposal));
    }
}

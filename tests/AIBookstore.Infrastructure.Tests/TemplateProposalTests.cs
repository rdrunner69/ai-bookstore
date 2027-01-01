using System.Text;
using AIBookstore.Application.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Infrastructure.Tests;

// #52, design section 6 and slice S10 (design tests 44 to 46).
public sealed class TemplateProposalTests : IDisposable
{
    // CRLF, double and trailing spaces, a tab, an art note, non-ASCII and no final newline.
    private const string Body =
        "Lena took the lantern.  \r\n\tShe said she was not afraid \u2013 not even of the caf\u00e9 cellar.\r\n\r\n"
        + "[art: a lantern on a stair]\r\nAt home, Lena hung up her coat.   ";

    private static readonly Edit[] Good =
    [
        new("Lena", "{name}"),
        new("She", "{He|She|They}"),
        new("she", "{he|she|they}"),
        new("Lena", "{name}", 1),
        new("her", "{his|her|their}")
    ];

    private const string Expected =
        "{name} took the lantern.  \r\n\t{He|She|They} said {he|she|they} was not afraid \u2013 not even of the caf\u00e9 cellar.\r\n\r\n"
        + "[art: a lantern on a stair]\r\nAt home, {name} hung up {his|her|their} coat.   ";

    private readonly TemplateSite _site = new();

    public void Dispose() => _site.Dispose();

    private void Arrange(string body = Body, string language = "en")
    {
        _site.Write(body, language, "\r\n");
        _site.Ai.Respond = data => Edit.Json(data, Good);
    }

    // T1: the model gets the body as data, apart from the instruction, with a schema.
    [Fact]
    public async Task ProposeAsync_ClassicStory_SendsExactBodyAsDataApartFromInstruction()
    {
        Arrange();

        await _site.Propose();

        var call = Assert.Single(_site.Ai.Calls);
        Assert.Equal(Body, call.Data);
        Assert.DoesNotContain("took the lantern", call.Instruction);
        Assert.DoesNotContain("took the lantern", call.Schema);
        Assert.Contains("\"edits\"", call.Schema);
    }

    // T2: only the spans change; every other byte of the body is kept.
    [Fact]
    public async Task ProposeAsync_ValidSpans_ChangesOnlyTheSpansByteForByte()
    {
        Arrange();
        var source = File.ReadAllBytes(_site.SourceFile);

        await _site.Propose();

        Assert.Equal(Encoding.UTF8.GetBytes(Expected), TemplateSite.BodyBytes(_site.DraftFile));
        Assert.Equal(source, File.ReadAllBytes(_site.SourceFile));
    }

    // T3: the draft is a loadable template that renders without braces in all wordings.
    [Theory]
    [InlineData(ChildWording.Boy, "Max took the lantern.", "up his coat")]
    [InlineData(ChildWording.Girl, "Max took the lantern.", "up her coat")]
    [InlineData(ChildWording.Neutral, "Max took the lantern.", "up their coat")]
    public async Task ProposeAsync_Draft_ParsesAndRendersEveryWording(ChildWording wording, string first, string coat)
    {
        Arrange();

        await _site.Propose();

        var story = StoryParser.Parse(File.ReadAllText(_site.DraftFile));
        Assert.True(story.IsTemplate);
        Assert.Equal("The Lantern", story.Title);
        Assert.Equal("class1-4", story.AgeGroup);
        Assert.Equal(["adventure"], story.Tags);
        Assert.True(ChildName.TryCreate("Max", out var name));
        var text = Personaliser.Personalise(story.Body, name!, wording);
        Assert.Contains(first, text);
        Assert.Contains(coat, text);
        Assert.DoesNotContain("{", text);
    }

    // T4: the result is a draft. Nothing is published or approved by proposing.
    [Fact]
    public async Task ProposeAsync_Success_WritesOnlyIntoTheDraftsFolder()
    {
        Arrange();

        var proposal = await _site.Propose();

        Assert.Equal(TemplateSite.Key, Seam.Get(proposal, "DraftId"));
        Assert.Equal(
            ["library/class1-4/story-7.txt", "templates-draft/class1-4/story-7.txt"],
            _site.AllFiles());
    }

    // T5: the draft gate serves the draft only in Development.
    [Fact]
    public async Task ProposeAsync_Draft_IsServedOnlyWhenDraftsAreAllowed()
    {
        Arrange();

        await _site.Propose();

        var production = _site.DraftCatalog(allowDrafts: false);
        Assert.Empty(await production.ListAsync(null));
        Assert.Null(await production.ReadAsync(TemplateSite.Key));
        var listed = Assert.Single(await _site.DraftCatalog(allowDrafts: true).ListAsync(null));
        Assert.Equal((TemplateSite.Key, true, true), (listed.Id, listed.IsTemplate, listed.IsDraft));
    }

    // T6: an existing draft, possibly edited by a person, is not overwritten.
    [Fact]
    public async Task ProposeAsync_DraftExists_RejectsAndKeepsIt()
    {
        Arrange();
        Directory.CreateDirectory(Path.GetDirectoryName(_site.DraftFile)!);
        File.WriteAllText(_site.DraftFile, "edited by a person");

        await AssertRejected("DraftExists", () => _site.Propose());

        Assert.Equal("edited by a person", File.ReadAllText(_site.DraftFile));
    }

    // T7: drafts may only go to a folder that the draft gate recognises.
    [Fact]
    public void AddTemplateProposals_FolderNotCalledTemplatesDraft_IsRefused()
    {
        _site.Write("Lena ran.");
        var contract = Seam.Type("IAiClient");
        var (client, _) = FakeAi.Create(contract);
        var services = _site.Services();
        services.AddSingleton(contract, client);

        var error = Record.Exception(() =>
            Seam.AddTemplateProposals(services, Path.Combine(_site.Temp, "templates")));

        var inner = error is System.Reflection.TargetInvocationException t ? t.InnerException : error;
        Assert.IsType<ArgumentException>(inner);
    }

    internal static async Task AssertRejected(string reason, Func<Task> act)
    {
        var error = await Record.ExceptionAsync(act);
        Assert.NotNull(error);
        Assert.True(error!.GetType().Name == "TemplateProposalException",
            $"Expected TemplateProposalException({reason}), got {error.GetType().Name}: {error.Message}");
        Assert.Equal(reason, Seam.Get(error, "Reason")!.ToString());
    }
}

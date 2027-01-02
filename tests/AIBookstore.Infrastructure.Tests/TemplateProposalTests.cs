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
        + "[art: Lena on a stair]\r\nAt home, Lena hung up her coat.   ";

    private static readonly Edit[] Good =
    [
        new("Lena", "{name}"),
        new("She", "{He|She|They}", "She said"),
        new("she", "{he|she|they}", "said she"),
        new("her", "{his|her|their}", "hung up her coat")
    ];

    private const string Expected =
        "{name} took the lantern.  \r\n\t{He|She|They} said {he|she|they} was not afraid \u2013 not even of the caf\u00e9 cellar.\r\n\r\n"
        + "[art: Lena on a stair]\r\nAt home, {name} hung up {his|her|their} coat.   ";

    private readonly TemplateSite _site = new();

    public void Dispose() => _site.Dispose();

    private void Arrange(string body = Body, string language = "en")
    {
        _site.Write(body, language, "\r\n");
        _site.Ai.Respond = _ => Edit.Json(Good);
    }

    // T1: the model gets the body as data, apart from the instruction, with a schema.
    [Fact]
    public async Task ProposeAsync_ClassicStory_SendsExactBodyAsDataApartFromInstruction()
    {
        Arrange();

        await _site.Accepted();

        var call = Assert.Single(_site.Ai.Calls);
        Assert.Equal(Body, call.Data);
        Assert.DoesNotContain("took the lantern", call.Instruction);
        Assert.DoesNotContain("took the lantern", call.Schema);
        Assert.Contains("\"edits\"", call.Schema);
        Assert.Contains("\"occurrences\"", call.Schema);
        Assert.Contains("\"occurrence\"", call.Schema);
        Assert.Contains("\"context\"", call.Schema);
        Assert.DoesNotContain("offset", call.Schema);
        Assert.DoesNotContain("offset", call.Instruction);
    }

    // T2: only the spans change; every other byte of the body is kept.
    [Fact]
    public async Task ProposeAsync_ValidSpans_ChangesOnlyTheSpansByteForByte()
    {
        Arrange();
        var source = File.ReadAllBytes(_site.SourceFile);

        await _site.Accepted();

        Assert.Equal(Encoding.UTF8.GetBytes(Expected), TemplateSite.BodyBytes(_site.DraftFile));
        Assert.Equal(source, File.ReadAllBytes(_site.SourceFile));
    }

    // #80 T7: the draft keeps the credit of its story.
    [Fact]
    public async Task ProposeAsync_StoryWithSource_DraftKeepsTheSourceHeader()
    {
        Arrange();
        var text = File.ReadAllText(_site.SourceFile).Replace("TITLE: The Lantern", "TITLE: The Lantern\r\nSOURCE: Brothers Grimm");
        File.WriteAllText(_site.SourceFile, text);

        await _site.Accepted();

        var header = File.ReadAllText(_site.DraftFile).ReplaceLineEndings("\n").Split('\n').TakeWhile(line => line != "---");
        Assert.Contains("SOURCE: Brothers Grimm", header);
    }

    // T3: the draft is a loadable template that renders without braces in all wordings.
    [Theory]
    [InlineData(ChildWording.Boy, "Max took the lantern.", "up his coat")]
    [InlineData(ChildWording.Girl, "Max took the lantern.", "up her coat")]
    [InlineData(ChildWording.Neutral, "Max took the lantern.", "up their coat")]
    public async Task ProposeAsync_Draft_ParsesAndRendersEveryWording(ChildWording wording, string first, string coat)
    {
        Arrange();

        await _site.Accepted();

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

        var proposal = await _site.Accepted();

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

        await _site.Accepted();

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

    // T2: "occurrence" picks one word inside the context; its neighbours stay.
    [Theory]
    [InlineData(1, "{name} said {he|she|they} knew she could.")]
    [InlineData(2, "{name} said she knew {he|she|they} could.")]
    public async Task ProposeAsync_OccurrenceInContext_ChangesThatWordOnly(int occurrence, string expected)
    {
        _site.Write("Lena said she knew she could.");
        _site.Ai.Respond = _ => Edit.Json(
            new("Lena", "{name}"), new("she", "{he|she|they}", "she knew she could", occurrence));

        await _site.Accepted();

        Assert.Equal(Encoding.UTF8.GetBytes(expected), TemplateSite.BodyBytes(_site.DraftFile));
    }

    // T13: the code finds whole words only; "Lenard" and "Lenas" are not "Lena".
    [Fact]
    public async Task ProposeAsync_NameEdit_ReplacesEveryWholeWordAndNothingElse()
    {
        _site.Write("Lenard waved at Lena. Lena's hat and Lenas map: (Lena)");
        _site.Ai.Respond = _ => Edit.Json(new Edit("Lena", "{name}"));

        await _site.Accepted();

        Assert.Equal(
            Encoding.UTF8.GetBytes("Lenard waved at {name}. {name}'s hat and Lenas map: ({name})"),
            TemplateSite.BodyBytes(_site.DraftFile));
    }

    // T14: number headings and art lines are never replaced; the editor is told the name is still there.
    [Theory]
    [InlineData("1. Lena and the pond")]
    [InlineData("2) Lena again")]
    [InlineData("CHAPTER II: Lena")]
    [InlineData("  [art: Lena by a pond]")]
    public async Task ProposeAsync_NameOnProtectedLine_IsLeftAndWarned(string line)
    {
        _site.Write(line + "\r\nLena ran.\r\n");
        _site.Ai.Respond = _ => Edit.Json(new Edit("Lena", "{name}"));

        var proposal = await _site.Accepted();

        Assert.Equal(
            Encoding.UTF8.GetBytes(line + "\r\n{name} ran.\r\n"), TemplateSite.BodyBytes(_site.DraftFile));
        Assert.Contains("NameLeft", TemplateSite.WarningCodes(proposal));
    }

    // T14: a sentence that merely starts with a number is story text.
    [Theory]
    [InlineData("3 ducks followed Lena.", "3 ducks followed {name}.")]
    [InlineData("1. Then Lena ran home.", "1. Then {name} ran home.")]
    public async Task ProposeAsync_NumberedSentence_IsStillStoryText(string body, string expected)
    {
        _site.Write(body);
        _site.Ai.Respond = _ => Edit.Json(new Edit("Lena", "{name}"));

        await _site.Accepted();

        Assert.Equal(Encoding.UTF8.GetBytes(expected), TemplateSite.BodyBytes(_site.DraftFile));
    }

    // T11: a copy of the fragment on a protected line does not make it ambiguous.
    [Fact]
    public async Task ProposeAsync_ContextAlsoInArtNote_UsesTheStoryLine()
    {
        _site.Write("[art: She smiled]\nLena sat. She smiled.");
        _site.Ai.Respond = _ => Edit.Json(new("Lena", "{name}"), new("She", "{He|She|They}", "She smiled"));

        await _site.Accepted();

        Assert.Equal(
            Encoding.UTF8.GetBytes("[art: She smiled]\n{name} sat. {He|She|They} smiled."),
            TemplateSite.BodyBytes(_site.DraftFile));
    }

    // T16: exactly 200 edits are still accepted.
    [Fact]
    public async Task ProposeAsync_200Edits_AreAllApplied()
    {
        var days = Enumerable.Range(1, 199).ToArray();
        _site.Write("Lena began.\n" + string.Concat(days.Select(d => $"Day {d} she ran.\n")));
        _site.Ai.Respond = _ => Edit.Json(
            [new Edit("Lena", "{name}"), .. days.Select(d => new Edit("she", "{he|she|they}", $"Day {d} she"))]);

        await _site.Accepted();

        Assert.Equal(
            Encoding.UTF8.GetBytes(
                "{name} began.\n" + string.Concat(days.Select(d => $"Day {d} {{he|she|they}} ran.\n"))),
            TemplateSite.BodyBytes(_site.DraftFile));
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

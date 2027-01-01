namespace AIBookstore.Infrastructure.Tests;

// #52: what the model proposes is never trusted. A refused proposal writes nothing.
// Single bad edits are skipped instead: see TemplateProposalSkipTests.
public sealed class TemplateProposalRejectionTests : IDisposable
{
    private const string Body = "Lena walked into the forest. She smiled at Lenard.\n[art: Lena by a pond]\n";

    private static readonly Edit Name = new("Lena", "{name}");
    private static readonly Edit She = new("She", "{He|She|They}", "She smiled");

    private readonly TemplateSite _site = new();

    public void Dispose() => _site.Dispose();

    private async Task AssertRefused(string reason)
    {
        await TemplateProposalTests.AssertRejected(reason, () => _site.Propose());

        Assert.Equal(["library/class1-4/story-7.txt"], _site.AllFiles());
    }

    private Task AssertRefused(string reason, params Edit[] edits)
    {
        _site.Ai.Respond = _ => Edit.Json(edits);
        return AssertRefused(reason);
    }

    // T8: the answer must be a list of edits in one of the two exact shapes, never rewritten text.
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"text\":\"A completely new story.\"}")]
    [InlineData("{\"edits\":\"{name}\"}")]
    [InlineData("{\"edits\":[null]}")]
    // Missing or wrongly typed fields of a name edit.
    [InlineData("{\"edits\":[{\"original\":\"Lena\",\"occurrences\":\"all\"}]}")]
    [InlineData("{\"edits\":[{\"token\":\"{name}\",\"occurrences\":\"all\"}]}")]
    [InlineData("{\"edits\":[{\"original\":\"\",\"token\":\"{name}\",\"occurrences\":\"all\"}]}")]
    [InlineData("{\"edits\":[{\"original\":\"Lena\",\"token\":\"{name}\"}]}")]
    [InlineData("{\"edits\":[{\"original\":\"Lena\",\"token\":\"{name}\",\"occurrences\":\"first\"}]}")]
    [InlineData("{\"edits\":[{\"original\":\"Lena\",\"token\":\"{name}\",\"occurrences\":1}]}")]
    [InlineData("{\"edits\":[{\"original\":\"Lena\",\"token\":\"{name}\",\"context\":\"Lena walked\"}]}")]
    // The retired offset form, and any other extra field.
    [InlineData("{\"edits\":[{\"offset\":0,\"original\":\"Lena\",\"token\":\"{name}\",\"reason\":\"r\"}]}")]
    [InlineData("{\"edits\":[{\"original\":\"Lena\",\"token\":\"{name}\",\"occurrences\":\"all\",\"offset\":0}]}")]
    public async Task ProposeAsync_MalformedAnswer_IsRejected(string answer)
    {
        _site.Write(Body);
        _site.Ai.Respond = _ => answer;

        await AssertRefused("InvalidResponse");
    }

    // T8: a wording edit needs its context, and can never mean "every one". A good name edit stands beside it.
    [Theory]
    [InlineData("")]
    [InlineData(",\"context\":\"\"")]
    [InlineData(",\"context\":7")]
    [InlineData(",\"occurrences\":\"all\"")]
    [InlineData(",\"context\":\"She smiled\",\"occurrences\":\"all\"")]
    [InlineData(",\"context\":\"She smiled\",\"occurrence\":\"1\"")]
    [InlineData(",\"context\":\"She smiled\",\"occurrence\":1.5")]
    public async Task ProposeAsync_MalformedWordingEdit_IsRejected(string fields)
    {
        _site.Write(Body);
        _site.Ai.Respond = _ =>
            "{\"edits\":[{\"original\":\"Lena\",\"token\":\"{name}\",\"occurrences\":\"all\"},"
            + "{\"original\":\"She\",\"token\":\"{He|She|They}\"" + fields + "}]}";

        await AssertRefused("InvalidResponse");
    }

    // T8: a context is a sentence fragment (200 characters at most), not the story sent back.
    [Fact]
    public async Task ProposeAsync_ContextLongerThan200Characters_IsRejected()
    {
        var context = "She smiled " + new string('a', 190);
        _site.Write("Lena ran. " + context);

        await AssertRefused("InvalidResponse", Name, new("She", "{He|She|They}", context));
    }

    // T9
    [Fact]
    public async Task ProposeAsync_NoEdits_IsRejected()
    {
        _site.Write(Body);

        await AssertRefused("NoNameReplaced");
    }

    // T9: a name that stands only on protected lines is not replaced, so there is nothing to draft.
    [Fact]
    public async Task ProposeAsync_NameOnlyInArtAndHeading_IsRejected()
    {
        _site.Write("1. Lena\nShe ran.\n[art: Lena]\n");

        await AssertRefused("NoNameReplaced", Name);
    }

    // T16: the list of edits is bounded at 200.
    [Fact]
    public async Task ProposeAsync_201Edits_IsRejected()
    {
        var days = Enumerable.Range(1, 200).ToArray();
        _site.Write("Lena began.\n" + string.Concat(days.Select(d => $"Day {d} she ran.\n")));

        await AssertRefused("TooManyEdits",
            [Name, .. days.Select(d => new Edit("she", "{he|she|they}", $"Day {d} she"))]);
    }

    // T18: nothing is sent to the model when the request cannot succeed.
    [Theory]
    [InlineData("Lena ran home.", "ProtagonistNotFound", "Otto")]
    [InlineData("Lena ran {home}.", "BraceInSource", "Lena")]
    public async Task ProposeAsync_UnusableSource_IsRejectedWithoutAiCall(string body, string reason, string name)
    {
        _site.Write(body);

        await TemplateProposalTests.AssertRejected(reason, () => _site.Propose(name));

        Assert.Empty(_site.Ai.Calls);
        Assert.Equal(["library/class1-4/story-7.txt"], _site.AllFiles());
    }

    // T19
    [Theory]
    [InlineData("class1-4/missing")]
    [InlineData("../library/class1-4/story-7")]
    public async Task ProposeAsync_UnknownStoryKey_ThrowsStoryNotFoundWithoutAiCall(string key)
    {
        _site.Write(Body);
        var ai = _site.Ai;

        var error = await Record.ExceptionAsync(() => _site.Propose(key: key));

        Assert.Equal("StoryNotFoundException", error?.GetType().Name);
        Assert.Empty(ai.Calls);
    }

    // T20
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ProposeAsync_BlankProtagonist_ThrowsArgumentExceptionWithoutAiCall(string name)
    {
        _site.Write(Body);
        var ai = _site.Ai;

        await Assert.ThrowsAnyAsync<ArgumentException>(() => _site.Propose(name));

        Assert.Empty(ai.Calls);
    }
}

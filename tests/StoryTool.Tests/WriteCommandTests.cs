using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using AIBookstore.Application.Books;
using AIBookstore.Application.Writing;

namespace StoryTool.Tests;

/// <summary>
/// #65 slice 3f, design section 13: StoryTool write. The writer is a fake and every folder is a temp folder.
/// WriteSetup and the "writing" parameter of RunAsync do not exist yet, so they are reached by reflection.
/// </summary>
public sealed partial class WriteCommandTests : IDisposable
{
    private const string Marker = "PARAGRAPHMARKER";
    private const string Stem = "20270102-030405-adventure-preschool-de";

    private sealed class Genres : IStoryGenreCatalog
    {
        IReadOnlyList<GenreDefinition> IStoryGenreCatalog.Genres =>
        [
            new("adventure", ["preschool"], [], "g"),
            new("mystery", ["preschool"], [], "g")
        ];

        public IReadOnlyList<string> Interests => ["animals", "space"];
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    // Three events of one word each: exactly three paragraphs.
    private sealed class FakeWriter : IStoryWriter
    {
        public List<StoryRequest> Outlines { get; } = [];
        public List<int> Written { get; } = [];
        public int Reviews { get; private set; }
        public int Finishes { get; private set; }
        public Exception? OutlineError { get; set; }
        public Exception? FinishError { get; set; }
        public Func<int, Exception?> ParagraphError { get; set; } = _ => null;
        public Action<StoryDraft>? BeforeParagraph { get; set; }
        public IReadOnlyList<ReviewFinding> Findings { get; set; } = [];
        public IReadOnlyList<StoryWarning> Warnings { get; set; } = [];

        public Task<StoryDraft> CreateOutlineAsync(StoryRequest request, CancellationToken ct = default)
        {
            Outlines.Add(request);
            if (OutlineError is not null) throw OutlineError;
            var events = new[] { "e1", "e2", "e3" }
                .Select(id => new StoryEvent(id, "b1", "s", "p1", [], 1, "a", [], [], [], [], [], [], []))
                .ToArray();
            var outline = new StoryOutline("Title", "Premise", "Theme", 100, [], [], [], [], [], events);
            return Task.FromResult(new StoryDraft(request, outline, [], []));
        }

        public Task<StoryDraft> WriteNextParagraphAsync(StoryDraft draft, CancellationToken ct = default)
        {
            var index = draft.Paragraphs.Count;
            BeforeParagraph?.Invoke(draft);
            if (ParagraphError(index) is { } error) throw error;
            Written.Add(index);
            var paragraph = new WrittenParagraph(draft.Outline.Events[index].Id, index, $"{Marker} {index} {{name}}.");
            return Task.FromResult(draft with { Paragraphs = [.. draft.Paragraphs, paragraph], Warnings = Warnings });
        }

        public Task<IReadOnlyList<ReviewFinding>> ReviewAsync(StoryDraft draft, CancellationToken ct = default)
        {
            Reviews++;
            return Task.FromResult(Findings);
        }

        public Task<WrittenStory> Finish(StoryDraft draft, CancellationToken ct = default)
        {
            Finishes++;
            if (FinishError is not null) throw FinishError;
            var pages = Enumerable.Range(0, 24).Select(_ => new BookPage(BookPageKind.Text, "t", "")).ToArray();
            var text = "TITLE: Title\n---\n" + string.Join("\n\n", draft.Paragraphs.Select(p => p.Text)) + "\n";
            return Task.FromResult(new WrittenStory(text, new BookPlan(pages, null), draft.Warnings));
        }
    }

    private readonly string _root = Directory.CreateTempSubdirectory("write-").FullName;
    private readonly StringWriter _out = new();
    private readonly StringWriter _err = new();
    private readonly FakeWriter _writer = new();

    private string Library => Path.Combine(_root, "story-library");
    private string Variants => Path.Combine(_root, "story-library-variants");
    private string Drafts => Path.Combine(_root, "story-drafts");
    private string Console => _out.ToString() + _err;

    public WriteCommandTests()
    {
        Directory.CreateDirectory(Library);
        Directory.CreateDirectory(Variants);
    }

    public void Dispose()
    {
        _out.Dispose();
        _err.Dispose();
        RemoveLinks();
        Directory.Delete(_root, true);
    }

    private Task<int> Write(params string[] more) =>
        Run(["write", "--lang", "de", "--age", "preschool", "--genre", "adventure", "--pages", "24", .. more]);

    private Task<int> Run(params string[] args) => Run(args, Drafts, configured: true);

    private Task<int> Run(string[] args, string outputFolder, bool configured)
    {
        var setupType = typeof(StoryToolApp).Assembly.GetType("StoryTool.WriteSetup");
        Assert.True(setupType is not null, "Missing seam: record StoryTool.WriteSetup");
        var run = typeof(StoryToolApp).GetMethod("RunAsync")!;
        var parameters = run.GetParameters();
        Assert.True(parameters.Any(p => p.Name == "writing"), "Missing seam: RunAsync parameter 'writing'");

        var setup = configured
            ? Activator.CreateInstance(setupType!, _writer, new Genres(), outputFolder,
                (IReadOnlyList<string>)[Library, Variants], new FixedClock())
            : null;
        if (_move is not null && setup is WriteSetup real) setup = real with { Move = _move };
        if (setup is WriteSetup chosen) setup = chosen with { Claude = _claude };
        var factory = Expression.Lambda(
            typeof(Func<>).MakeGenericType(setupType!), Expression.Constant(setup, setupType!)).Compile();

        var values = parameters.Select(p => p.Name switch
        {
            "args" => args,
            "output" => _out,
            "error" => _err,
            "catalog" => (object?)(Func<AIBookstore.Application.Stories.IStoryCatalog?>)(() => null),
            "propose" => (Func<string, string, Task<int>>)((_, _) => Task.FromResult(0)),
            "writing" => factory,
            _ => null
        }).ToArray();
        return (Task<int>)run.Invoke(null, values)!;
    }

    private static string[] Files(string folder) =>
        Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)!).Order().ToArray()
            : [];

    private string[] AllFiles() => Directory.GetFiles(_root, "*", SearchOption.AllDirectories);

    private string Draft(string name = Stem) => Path.Combine(Drafts, name + ".draft.json");

    private static StoryDraft ReadDraft(string path) =>
        JsonSerializer.Deserialize<StoryDraft>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(l => l.TrimEnd('\r')).ToArray();

    // T4
    [Fact]
    public async Task Write_ValidRequest_WritesDraftReviewAndStoryAndExitsZero()
    {
        var saved = new List<int>();
        _writer.BeforeParagraph = _ => saved.Add(File.Exists(Draft()) ? ReadDraft(Draft()).Paragraphs.Count : -1);

        var code = await Write();

        Assert.Equal(0, code);
        Assert.Equal([0, 1, 2], saved);
        Assert.Equal([Stem + ".draft.json", Stem + ".review.txt", Stem + ".txt"], Files(Drafts));
        Assert.Equal(3, ReadDraft(Draft()).Paragraphs.Count);
        Assert.Equal($"TITLE: Title\n---\n{Marker} 0 {{name}}.\n\n{Marker} 1 {{name}}.\n\n{Marker} 2 {{name}}.\n",
            File.ReadAllText(Path.Combine(Drafts, Stem + ".txt")));
        var request = Assert.Single(_writer.Outlines);
        Assert.Equal(("de", "preschool", "adventure", 24), (request.Language, request.AgeGroup, request.GenreId, request.PageCount));
        Assert.Empty(request.InterestIds);
        Assert.Equal((1, 1), (_writer.Reviews, _writer.Finishes));
        Assert.Contains("paragraph 1/3", _out.ToString());
        Assert.Contains("paragraph 3/3", _out.ToString());
        var last = Lines(_out.ToString())[^1];
        Assert.Contains(Draft(), last);
        Assert.Contains(Path.Combine(Drafts, Stem + ".review.txt"), last);
        Assert.Contains(Path.Combine(Drafts, Stem + ".txt"), last);
    }

    // T5
    [Theory]
    [InlineData("write")]
    [InlineData("write --age preschool --genre adventure --pages 24")]
    [InlineData("write --lang de --genre adventure --pages 24")]
    [InlineData("write --lang de --age preschool --pages 24")]
    [InlineData("write --lang de --age preschool --genre adventure")]
    [InlineData("write --lang de --lang en --age preschool --genre adventure --pages 24")]
    [InlineData("write --lang de --age preschool --genre adventure --pages 24 --pages 32")]
    [InlineData("write --lang de --age preschool --genre adventure --pages many")]
    [InlineData("write --lang de --age preschool --genre adventure --pages 24 --name Mia")]
    [InlineData("write --lang de --age preschool --genre adventure --pages 24 dragons")]
    [InlineData("write --lang de --age preschool --genre adventure --pages")]
    [InlineData("write --resume draft.json --lang de")]
    [InlineData("write --resume draft.json --out somewhere")]
    public async Task Write_MissingOrRepeatedOption_ExitsTwoWithoutWriting(string line)
    {
        var code = await Run(line.Split(' '));

        Assert.Equal(2, code);
        Assert.Empty(_writer.Outlines);
        Assert.Empty(_writer.Written);
        Assert.Empty(AllFiles());
        Assert.NotEqual("", _err.ToString());
    }

    // T5 (not set up, design exit code 2)
    [Fact]
    public async Task Write_NotSetUp_ExitsTwo()
    {
        var code = await Run(
            ["write", "--lang", "de", "--age", "preschool", "--genre", "adventure", "--pages", "24"],
            Drafts, configured: false);

        Assert.Equal(2, code);
        Assert.NotEqual("", _err.ToString());
        Assert.Empty(AllFiles());
    }

    // T6
    [Fact]
    public async Task Write_Interests_ArePassedInTheRequest()
    {
        var code = await Write("--interest", "space", "--interest", "animals");

        Assert.Equal(0, code);
        Assert.Equal(["space", "animals"], Assert.Single(_writer.Outlines).InterestIds);
    }

    // T7
    [Fact]
    public async Task Write_RequestRefused_ExitsTwoWithMessage()
    {
        _writer.OutlineError = new ArgumentException("Unknown genre.");

        var code = await Run("write", "--lang", "de", "--age", "preschool", "--genre", "nope", "--pages", "24");

        Assert.Equal(2, code);
        Assert.Contains("Unknown genre.", Console);
        Assert.Contains("adventure", Console);
        Assert.Contains("mystery", Console);
        Assert.Empty(_writer.Written);
        Assert.Empty(AllFiles());
        Assert.DoesNotContain("--resume", Console);
    }

    // T8
    [Theory]
    [InlineData("story-library", false)]
    [InlineData("STORY-LIBRARY", false)]
    [InlineData("story-library/", false)]
    [InlineData("story-library/preschool", false)]
    [InlineData("story-library-variants", false)]
    [InlineData("story-library-variants/de", false)]
    [InlineData("story-drafts/../story-library", false)]
    [InlineData("story-library", true)]
    public async Task Write_OutputInsideLibraryOrVariants_ExitsTwo(string relative, bool fromSetup)
    {
        // The data uses '/'; each system gets its own separator, and a trailing one is kept.
        var folder = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        string[] args = ["write", "--lang", "de", "--age", "preschool", "--genre", "adventure", "--pages", "24"];

        var code = fromSetup
            ? await Run(args, folder, configured: true)
            : await Run([.. args, "--out", folder], Drafts, configured: true);

        Assert.Equal(2, code);
        Assert.Empty(_writer.Outlines);
        Assert.Empty(AllFiles());
        Assert.NotEqual("", _err.ToString());
    }

    // T9
    [Theory]
    [InlineData("story-library-x")]
    [InlineData("story-library-variants-old")]
    public async Task Write_SiblingWithSamePrefix_IsAllowed(string name)
    {
        var folder = Path.Combine(_root, name);

        var code = await Write("--out", folder);

        Assert.Equal(0, code);
        Assert.Equal([Stem + ".draft.json", Stem + ".review.txt", Stem + ".txt"], Files(folder));
        Assert.Empty(Files(Drafts));
    }

    // T10
    [Theory]
    [InlineData(".draft.json")]
    [InlineData(".review.txt")]
    [InlineData(".txt")]
    public async Task Write_ExistingStem_DoesNotOverwrite(string taken)
    {
        Directory.CreateDirectory(Drafts);
        File.WriteAllText(Path.Combine(Drafts, Stem + taken), "old");
        File.WriteAllText(Path.Combine(Drafts, Stem + "-2" + taken), "older");

        var code = await Write();

        Assert.Equal(0, code);
        Assert.Equal("old", File.ReadAllText(Path.Combine(Drafts, Stem + taken)));
        Assert.Equal("older", File.ReadAllText(Path.Combine(Drafts, Stem + "-2" + taken)));
        Assert.Equal(5, Files(Drafts).Length);
        Assert.True(File.Exists(Path.Combine(Drafts, Stem + "-3.txt")));
        Assert.True(File.Exists(Draft(Stem + "-3")));
        Assert.True(File.Exists(Path.Combine(Drafts, Stem + "-3.review.txt")));
    }

    // T11
    [Fact]
    public async Task Write_WarningsAndFindings_ArePrintedAndSavedCountingFromOne()
    {
        _writer.Warnings = [new StoryWarning(StoryWarningCode.LongSentence, "e2", 1)];
        _writer.Findings = [new(2, "Robin appears suddenly."), new(0, "review_unavailable")];

        var code = await Write();

        Assert.Equal(0, code);
        string[] expected =
        [
            "WARNING LongSentence paragraph 2 (event e2)",
            "REVIEW paragraph 2: Robin appears suddenly.",
            "REVIEW story: review_unavailable",
            "Book: 24 pages"
        ];
        var printed = Lines(_out.ToString());
        var saved = Lines(File.ReadAllText(Path.Combine(Drafts, Stem + ".review.txt")));
        foreach (var line in expected)
        {
            Assert.Contains(line, printed);
            Assert.Contains(line, saved);
        }
    }

    // T12
    [Fact]
    public async Task Write_Finding_IsOneLineWithoutNameToken()
    {
        _writer.Findings = [new(1, "{name} is\r\nlost\u0007 near\u001b the gate of {name}.")];

        var code = await Write();

        // The console names the cause if the run fails.
        Assert.True(code == 0, $"Exit code {code}: {Console}");
        var saved = File.ReadAllText(Path.Combine(Drafts, Stem + ".review.txt"));
        foreach (var text in new[] { _out.ToString(), saved })
        {
            var line = Assert.Single(Lines(text), l => l.StartsWith("REVIEW "));
            Assert.StartsWith("REVIEW paragraph 1: Kim is", line);
            Assert.Contains("lost near the gate of Kim.", line);
            Assert.DoesNotContain(line, char.IsControl);
            Assert.DoesNotContain("{name}", text);
        }
    }

    // T13
    [Fact]
    public async Task Write_ParagraphFails_KeepsDraftPrintsResumeAndExitsOne()
    {
        _writer.ParagraphError = i => i == 1 ? new StoryWritingException("too_long", "paragraph", "e2", 1) : null;

        var code = await Write();

        Assert.Equal(1, code);
        Assert.Equal([Stem + ".draft.json"], Files(Drafts));
        Assert.Single(ReadDraft(Draft()).Paragraphs);
        Assert.Contains("too_long", Console);
        Assert.Contains("paragraph", Console);
        Assert.Contains("e2", Console);
        Assert.Contains($"Resume: StoryTool write --resume {Draft()}", Console);
        Assert.Equal(0, _writer.Finishes);
    }

    // T14
    [Fact]
    public async Task Write_FinishRejected_KeepsDraftAndReviewWithoutStoryFile()
    {
        _writer.FinishError = new StoryWritingException("TooShort", "finish");

        var code = await Write();

        Assert.Equal(1, code);
        Assert.Equal([Stem + ".draft.json", Stem + ".review.txt"], Files(Drafts));
        Assert.Equal(3, ReadDraft(Draft()).Paragraphs.Count);
        Assert.Contains("TooShort", Console);
        Assert.Contains($"Resume: StoryTool write --resume {Draft()}", Console);
    }

    // T15
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Write_ModelUnreachable_ExitsOne(bool timeout)
    {
        _writer.OutlineError = timeout ? new TaskCanceledException() : new HttpRequestException("connection refused");

        var code = await Write();

        Assert.Equal(1, code);
        Assert.Single(_writer.Outlines);
        Assert.Empty(AllFiles());
        Assert.NotEqual("", _err.ToString());
        Assert.DoesNotContain("--resume", Console);
    }

    // T16
    [Fact]
    public async Task Write_Resume_ContinuesAtNextParagraphWithoutNewOutline()
    {
        _writer.ParagraphError = i => i == 1 ? new HttpRequestException("down") : null;
        Assert.Equal(1, await Write());
        _writer.ParagraphError = _ => null;
        _writer.Written.Clear();

        var code = await Run("write", "--resume", Draft());

        Assert.Equal(0, code);
        Assert.Single(_writer.Outlines);
        Assert.Equal([1, 2], _writer.Written);
        Assert.Equal([Stem + ".draft.json", Stem + ".review.txt", Stem + ".txt"], Files(Drafts));
        Assert.Equal(3, ReadDraft(Draft()).Paragraphs.Count);
        Assert.Contains($"{Marker} 0", File.ReadAllText(Path.Combine(Drafts, Stem + ".txt")));
    }

    // T17
    [Theory]
    [InlineData("missing")]
    [InlineData("garbage")]
    [InlineData("empty-object")]
    [InlineData("outside")]
    public async Task Write_ResumeBadOrOutsideFile_ExitsOne(string kind)
    {
        Directory.CreateDirectory(Drafts);
        var path = Draft("bad");
        if (kind == "garbage") File.WriteAllText(path, "{not json");
        if (kind == "empty-object") File.WriteAllText(path, "{}");
        if (kind == "outside")
        {
            // A good draft, but not in the output folder in force.
            Assert.Equal(0, await Write("--out", Path.Combine(_root, "elsewhere")));
            path = Path.Combine(_root, "elsewhere", Stem + ".draft.json");
            _writer.Written.Clear();
        }

        var before = AllFiles().Order().Select(f => f + File.ReadAllText(f)).ToArray();

        var code = await Run("write", "--resume", path);

        Assert.Equal(1, code);
        Assert.Empty(_writer.Written);
        Assert.NotEqual("", _err.ToString());
        Assert.Equal(before, AllFiles().Order().Select(f => f + File.ReadAllText(f)).ToArray());
    }

    // T18
    [Fact]
    public async Task Write_Output_ContainsNoParagraphText()
    {
        var code = await Write();

        Assert.Equal(0, code);
        Assert.Contains(Marker, File.ReadAllText(Path.Combine(Drafts, Stem + ".txt")));
        Assert.DoesNotContain(Marker, Console);
    }
}

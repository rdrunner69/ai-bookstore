using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace StoryTool.Tests;

/// <summary>#61: StoryTool translate and the languages column of list.</summary>
public sealed class TranslateCommandTests : IDisposable
{
    private sealed class FakeAi : IAiClient
    {
        public List<string> Titles { get; } = [];
        public Func<string, string> Translate { get; set; } = German;
        public Action? OnRequest { get; set; }

        public static string German(string text) => "Und die " + text.Replace("fox", "der");
        public int Calls { get; private set; }
        public bool Down { get; set; }

        public Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default)
        {
            Calls++;
            OnRequest?.Invoke();
            if (Down) throw new HttpRequestException("connection refused");
            using var json = JsonDocument.Parse(data);
            var paragraphs = json.RootElement.GetProperty("paragraphs").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Titles.Add(paragraphs[0]);
            return Task.FromResult(JsonSerializer.Serialize(new { translations = paragraphs.Select(Translate) }));
        }
    }

    private readonly string _root = Directory.CreateTempSubdirectory("translate-").FullName;
    private readonly StringWriter _out = new();
    private readonly StringWriter _err = new();
    private readonly FakeAi _ai = new();
    private readonly ServiceProvider _provider;

    private string Library => Path.Combine(_root, "library");
    private string Variants => Path.Combine(_root, "library-variants");

    public TranslateCommandTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStoryCatalog(Library);
        _provider = services.BuildServiceProvider();
        Directory.CreateDirectory(Library);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _out.Dispose();
        _err.Dispose();
        Directory.Delete(_root, true);
    }

    private Task<int> Run(params string[] args) =>
        StoryToolApp.RunAsync(
            args, _out, _err,
            () => _provider.GetRequiredService<IStoryCatalog>(),
            (_, _) => Task.FromResult(0),
            () => new TranslationSetup(_ai, new StoryVariantWriter(Library, Variants)));

    private void Story(string name, int words, string extra = "")
    {
        var directory = Directory.CreateDirectory(Path.Combine(Library, "preschool"));
        File.WriteAllText(Path.Combine(directory.FullName, name + ".txt"),
            $"TITLE: {name}\nAGE: preschool\n{extra}---\n" + string.Join(' ', Enumerable.Repeat("fox", words)) + ".\n");
    }

    private string VariantPath(string name, string language = "de") =>
        Path.Combine(Variants, language, "preschool", name + ".txt");

    private string[] Snapshot() =>
        Directory.EnumerateFiles(Library, "*", SearchOption.AllDirectories)
            .Order()
            .Select(f => f + "|" + File.ReadAllText(f) + "|" + File.GetLastWriteTimeUtc(f).Ticks)
            .ToArray();

    [Fact]
    public async Task All_TranslatesShortestFirstAndLeavesTheLibraryAlone()
    {
        Story("long", 60);
        Story("short", 10);
        Story("middle", 30);
        var before = Snapshot();

        Assert.Equal(0, await Run("translate", "--all"));

        Assert.Equal(["short", "middle", "long"], _ai.Titles);
        Assert.Contains("LANGUAGE: de", File.ReadAllText(VariantPath("short")));
        Assert.Equal(before, Snapshot());
        Assert.Empty(Directory.EnumerateFiles(Variants, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task SecondRun_SkipsWhatIsFinished()
    {
        Story("short", 10);
        Story("long", 30);
        Assert.Equal(0, await Run("translate", "--all", "--limit", "1"));
        Assert.False(File.Exists(VariantPath("long")));
        _ai.Titles.Clear();

        Assert.Equal(0, await Run("translate", "--all"));

        Assert.Equal(["long"], _ai.Titles);
    }

    [Fact]
    public async Task UnfinishedFile_IsTranslatedAgain_ButAReviewedOneIsNeverOverwritten()
    {
        Story("half", 10);
        Story("mine", 10);
        Directory.CreateDirectory(Path.GetDirectoryName(VariantPath("half"))!);
        File.WriteAllText(VariantPath("half"), "TITLE: Halb\n");
        File.WriteAllText(VariantPath("mine"), "TRANSLATION: reviewed\nmy broken edit");

        Assert.Equal(0, await Run("translate", "--all"));

        Assert.Contains("LANGUAGE: de", File.ReadAllText(VariantPath("half")));
        Assert.Equal("TRANSLATION: reviewed\nmy broken edit", File.ReadAllText(VariantPath("mine")));
    }

    [Fact]
    public async Task Failure_IsReportedAndTheBatchGoesOn()
    {
        Story("bad", 10);
        Story("good", 20);
        _ai.Translate = text => text == "bad" ? "" : FakeAi.German(text);

        Assert.Equal(1, await Run("translate", "--all"));

        Assert.Contains("preschool/bad: Empty", _err.ToString());
        Assert.False(File.Exists(VariantPath("bad")));
        Assert.True(File.Exists(VariantPath("good")));
        Assert.Contains("1 translated, 1 failed", _out.ToString());
    }

    [Fact]
    public async Task ModelUnreachable_StopsAfterThreeStories()
    {
        foreach (var name in new[] { "a", "b", "c", "d", "e" }) Story(name, 10);
        _ai.Down = true;

        Assert.Equal(1, await Run("translate", "--all"));

        Assert.Contains("0 translated, 3 failed", _out.ToString());
    }

    [Fact]
    public async Task Key_TranslatesThatStoryOnly()
    {
        Story("one", 10);
        Story("two", 10);

        Assert.Equal(0, await Run("translate", "--key", "preschool/two", "--lang", "de"));

        Assert.True(File.Exists(VariantPath("two")));
        Assert.False(File.Exists(VariantPath("one")));
    }

    [Fact]
    public async Task UnknownKey_ExitsOne()
    {
        Assert.Equal(1, await Run("translate", "--key", "preschool/none"));

        Assert.Contains("Story not found", _err.ToString());
    }

    [Fact]
    public async Task OriginalAlreadyInThatLanguage_IsSkipped()
    {
        Story("one", 10);

        Assert.Equal(0, await Run("translate", "--all", "--lang", "en"));

        Assert.Empty(_ai.Titles);
    }

    [Theory]
    [InlineData("translate")]
    [InlineData("translate --all --key a/b")]
    [InlineData("translate --lang fr --all")]
    [InlineData("translate --all --limit 0")]
    [InlineData("translate --all --limit")]
    [InlineData("translate --key")]
    [InlineData("translate --all --all")]
    public async Task BadArguments_ExitTwo(string line)
    {
        Assert.Equal(2, await Run(line.Split(' ')));

        Assert.Contains("--help", _err.ToString());
    }

    [Fact]
    public async Task List_ShowsWhichLanguagesEachStoryHas()
    {
        Story("one", 10);
        Story("two", 10);
        await Run("translate", "--key", "preschool/one");

        await Run("list");

        var lines = _out.ToString().Split('\n');
        Assert.Contains(lines, l => l.StartsWith("preschool/one ") && l.Contains(" en,de* "));
        Assert.Contains(lines, l => l.StartsWith("preschool/two ") && l.Contains(" en "));
    }

    [Fact]
    public void Writer_RefusesAVariantFolderInsideTheLibrary()
    {
        Assert.Throws<ArgumentException>(() => new StoryVariantWriter(Library, Path.Combine(Library, "variants")));
        Assert.Throws<ArgumentException>(() => new StoryVariantWriter(Library, Library));
    }

    // M3
    [Fact]
    public async Task ChangedStory_IsTranslatedAgain()
    {
        Story("one", 10);
        await Run("translate", "--all");
        Story("one", 12);
        _ai.Titles.Clear();

        Assert.Equal(0, await Run("translate", "--all"));

        Assert.Equal(["one"], _ai.Titles);
    }

    [Fact]
    public async Task FileReviewedWhileItsStoryIsTranslated_IsNotOverwritten()
    {
        Story("one", 10);
        _ai.OnRequest = () => Variant("one", "TRANSLATION: reviewed\nmine");

        Assert.Equal(0, await Run("translate", "--all"));

        Assert.Equal("TRANSLATION: reviewed\nmine", File.ReadAllText(VariantPath("one")));
        Assert.Empty(Directory.EnumerateFiles(Variants, "*.tmp", SearchOption.AllDirectories));
        Assert.Contains("0 translated", _out.ToString());
    }

    private void Variant(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(VariantPath(name))!);
        File.WriteAllText(VariantPath(name), text);
    }

    // A variant as written before the source hash existed.
    private static string Machine(string name, string body, string mark = "machine") =>
        $"TITLE: {name}\nAGE: preschool\nLANGUAGE: de\nTRANSLATION: {mark}\n---\n{body}\n";

    private const string Good = "Und der Fuchs und der Fuchs und der Fuchs und der Fuchs.";

    [Fact]
    public async Task Revalidate_DeletesBadMachineVariantsAndStampsGoodOnes()
    {
        foreach (var name in new[] { "good", "bad", "mine", "other", "none" }) Story(name, 4);
        Variant("good", Machine("good", Good));
        Variant("bad", Machine("bad", "The fox and the hen."));
        Variant("mine", Machine("mine", "fox fox fox fox.", "reviewed"));
        Variant("other", "TITLE: half\n");
        var before = Snapshot();

        Assert.Equal(0, await Run("translate", "--revalidate", "--lang", "de"));

        Assert.Equal(0, _ai.Calls);
        Assert.Equal(before, Snapshot());
        Assert.Contains("SOURCE: ", File.ReadAllText(VariantPath("good")));
        Assert.Contains(Good, File.ReadAllText(VariantPath("good")));
        Assert.False(File.Exists(VariantPath("bad")));
        Assert.Equal(Machine("mine", "fox fox fox fox.", "reviewed"), File.ReadAllText(VariantPath("mine")));
        Assert.Equal("TITLE: half\n", File.ReadAllText(VariantPath("other")));
        Assert.Contains("preschool/bad: Untranslated", _out.ToString());
        Assert.Contains("1 passed, 1 deleted, 1 reviewed, 1 left alone.", _out.ToString());
    }

    [Fact]
    public async Task Revalidate_DeletesAVariantOfAnEarlierText_AndCanBeRepeated()
    {
        Story("one", 4);
        Story("two", 4);
        Variant("one", Machine("one", Good));
        Variant("two", Machine("two", Good));
        await Run("translate", "--revalidate");
        var stamped = File.ReadAllText(VariantPath("two"));
        Story("one", 5);

        Assert.Equal(0, await Run("translate", "--revalidate"));

        Assert.False(File.Exists(VariantPath("one")));
        Assert.Equal(stamped, File.ReadAllText(VariantPath("two")));
        Assert.Contains("1 passed, 1 deleted", _out.ToString());
    }

    [Theory]
    [InlineData("translate --revalidate --limit 1")]
    [InlineData("translate --revalidate --revalidate")]
    public async Task Revalidate_BadArguments_ExitTwo(string line)
    {
        Assert.Equal(2, await Run(line.Split(' ')));
    }
}

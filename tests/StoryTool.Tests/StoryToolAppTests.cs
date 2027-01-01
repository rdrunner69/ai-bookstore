using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace StoryTool.Tests;

public sealed class StoryToolAppTests : IDisposable
{
    private readonly string _library = Directory.CreateTempSubdirectory("storytool-").FullName;
    private readonly StringWriter _out = new();
    private readonly StringWriter _err = new();
    private readonly List<(string Key, string Protagonist)> _proposed = [];
    private readonly ServiceProvider _provider;

    public StoryToolAppTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStoryCatalog(_library);
        _provider = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _out.Dispose();
        _err.Dispose();
        Directory.Delete(_library, true);
    }

    private Task<int> Run(params string[] args) =>
        StoryToolApp.RunAsync(
            args,
            _out,
            _err,
            () => _provider.GetRequiredService<IStoryCatalog>(),
            (key, protagonist) =>
            {
                _proposed.Add((key, protagonist));
                return Task.FromResult(0);
            });

    private void Story(string key, string age, string body, string? kind = null)
    {
        var path = Path.Combine(_library, key + ".txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var header = $"TITLE: The {Path.GetFileName(key)}\nTAGS: test\nAGE: {age}\n"
            + (kind is null ? string.Empty : $"KIND: {kind}\n");
        File.WriteAllText(path, header + "---\n" + body);
    }

    private static string Words(string prefix, int count) =>
        string.Join(' ', Enumerable.Range(1, count).Select(i => prefix + i)) + ".";

    private static string Paragraphs(int count, int words) =>
        string.Join("\n\n", Enumerable.Range(1, count).Select(p => Words($"p{p}w", words)));

    private string[] OutputLines() =>
        _out.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public async Task Help_ListsEveryCommandAndExitCode(string flag)
    {
        Assert.Equal(0, await Run(flag));

        var text = _out.ToString();
        foreach (var expected in new[] { "propose <storyKey> <protagonist>", "pages <storyKey>", "list", "check", "Exit codes" })
        {
            Assert.Contains(expected, text);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("propose onlykey")]
    [InlineData("pages")]
    [InlineData("pages a/b --page")]
    [InlineData("pages a/b --page zero")]
    [InlineData("pages a/b --page 0")]
    [InlineData("pages a/b --age toddler")]
    [InlineData("pages a/b --bogus 1")]
    [InlineData("pages a/b --page 1 --page 2")]
    [InlineData("list extra")]
    [InlineData("list --page 1")]
    [InlineData("check --age preschool")]
    public async Task BadArguments_ExitTwoWithAMessageAndNoOutput(string line)
    {
        Assert.Equal(2, await Run(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

        Assert.Contains("--help", _err.ToString());
        Assert.Empty(_out.ToString());
    }

    [Fact]
    public async Task Propose_PassesKeyAndProtagonistOn()
    {
        Assert.Equal(0, await Run("propose", "preschool/story-1", "Anne Lisbeth"));

        Assert.Equal(("preschool/story-1", "Anne Lisbeth"), Assert.Single(_proposed));
    }

    [Fact]
    public async Task Pages_PrintsEveryPageOfTheAgeDependentSplit()
    {
        Story("preschool/fox", "preschool", Paragraphs(3, 30));

        Assert.Equal(0, await Run("pages", "preschool/fox"));

        var lines = OutputLines();
        Assert.Contains("--- page 1 of 3 ---", lines);
        Assert.Contains("--- page 3 of 3 ---", lines);
        Assert.Contains(Words("p2w", 30), lines);
    }

    [Fact]
    public async Task Pages_WithPage_PrintsThatPageOnly()
    {
        Story("preschool/fox", "preschool", Paragraphs(3, 30));

        Assert.Equal(0, await Run("pages", "preschool/fox", "--page", "2"));

        var text = _out.ToString();
        Assert.Contains("--- page 2 of 3 ---", text);
        Assert.Contains("p2w1 ", text);
        Assert.DoesNotContain("p1w1 ", text);
        Assert.DoesNotContain("p3w1 ", text);
    }

    [Fact]
    public async Task Pages_WithAge_SplitsForThatAge()
    {
        Story("preschool/fox", "preschool", Paragraphs(3, 30));

        Assert.Equal(0, await Run("pages", "preschool/fox", "--age", "class1-4"));

        Assert.Contains("--- page 1 of 1 ---", OutputLines());
    }

    [Fact]
    public async Task Pages_ShowsNoArtLinesPageMarkersOrTokens()
    {
        Story("preschool/hat", "preschool",
            "[art: a hat on a hill]\n{name} found a hat.\n\n[page]\n\n{He is|She is|They are} happy.", "template");

        Assert.Equal(0, await Run("pages", "preschool/hat"));

        var text = _out.ToString();
        Assert.Contains("Kim found a hat.", text);
        Assert.Contains("They are happy.", text);
        Assert.DoesNotContain("[art", text);
        Assert.DoesNotContain("[page]", text);
        Assert.DoesNotContain("a hat on a hill", text);
        Assert.DoesNotContain("{", text);
    }

    [Theory]
    [InlineData("preschool/missing")]
    [InlineData("../outside")]
    public async Task Pages_UnknownStory_ExitsOne(string key)
    {
        Assert.Equal(1, await Run("pages", key));

        Assert.Contains($"Story not found: {key}", _err.ToString());
    }

    [Fact]
    public async Task Pages_BrokenStory_ExitsOneWithTheReason()
    {
        File.WriteAllText(Path.Combine(_library, "bad.txt"), "TITLE: Bad\nno separator");

        Assert.Equal(1, await Run("pages", "bad"));

        Assert.Contains("MissingSeparator", _err.ToString());
    }

    [Fact]
    public async Task Pages_PageBeyondTheEnd_ExitsOneAndSaysHowManyThereAre()
    {
        Story("preschool/fox", "preschool", Paragraphs(3, 30));

        Assert.Equal(1, await Run("pages", "preschool/fox", "--page", "4"));

        Assert.Contains("3 page(s)", _err.ToString());
        Assert.Empty(_out.ToString());
    }

    [Fact]
    public async Task List_ShowsKeyAgePageCountLanguagesAndTitle()
    {
        Story("preschool/fox", "preschool", Paragraphs(3, 30));
        Story("class1-4/owl", "class1-4", Paragraphs(2, 30));

        Assert.Equal(0, await Run("list"));

        var rows = OutputLines().Select(l => string.Join('|', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToList();
        Assert.Contains("class1-4/owl|class1-4|1|original|The|owl", rows);
        Assert.Contains("preschool/fox|preschool|3|original|The|fox", rows);
        Assert.Contains("2|stories", rows);
    }

    [Fact]
    public async Task List_WithAge_ShowsThatAgeGroupOnly()
    {
        Story("preschool/fox", "preschool", "Hi.");
        Story("class1-4/owl", "class1-4", "Hi.");

        Assert.Equal(0, await Run("list", "--age", "class1-4"));

        Assert.Contains("class1-4/owl", _out.ToString());
        Assert.DoesNotContain("preschool/fox", _out.ToString());
    }

    [Fact]
    public async Task Check_ReportsTooLongAndTooShortStoriesAndChangesNothing()
    {
        Story("preschool/fits", "preschool", Paragraphs(8, 30));
        Story("preschool/long", "preschool", Paragraphs(30, 30));
        Story("preschool/short", "preschool", "Hi.");
        Story("class1-4/roomy", "class1-4", Paragraphs(30, 80));
        var before = Snapshot();

        Assert.Equal(0, await Run("check"));

        var text = _out.ToString();
        Assert.Contains("preschool/long", text);
        Assert.Contains("TooLong", text);
        Assert.Contains("preschool/short", text);
        Assert.Contains("TooShort", text);
        Assert.DoesNotContain("preschool/fits", text);
        Assert.DoesNotContain("class1-4/roomy", text);
        Assert.Contains("2 of 4 stories", text);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task ListAndCheck_ReportAStoryThatCannotBeSplitAndContinue()
    {
        Story("preschool/brace", "preschool", "Text.\n\n[art: {x}]");
        Story("preschool/fox", "preschool", Paragraphs(8, 30));

        Assert.Equal(0, await Run("list"));
        Assert.Equal(0, await Run("check"));

        Assert.Contains("BraceInArtNote", _out.ToString());
        Assert.Contains("preschool/fox", _out.ToString());
    }

    [Theory]
    [InlineData("list")]
    [InlineData("check")]
    public async Task MissingLibrary_ExitsTwo(string command)
    {
        var code = await StoryToolApp.RunAsync(
            [command], _out, _err, () => null, (_, _) => Task.FromResult(0));

        Assert.Equal(2, code);
        Assert.Contains("library", _err.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private string[] Snapshot() =>
        Directory.EnumerateFiles(_library, "*", SearchOption.AllDirectories)
            .Order()
            .Select(f => f + "|" + File.ReadAllText(f) + "|" + File.GetLastWriteTimeUtc(f).Ticks)
            .ToArray();
}

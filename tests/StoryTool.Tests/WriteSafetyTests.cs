using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AIBookstore.Application.Writing;

namespace StoryTool.Tests;

// #65, PR #76 review findings. Every folder, link and target is inside the temp root.
public sealed partial class WriteCommandTests
{
    private readonly List<string> _links = [];

    // Links are removed first, so that cleaning up never follows one.
    private void RemoveLinks()
    {
        foreach (var link in _links)
        {
            Directory.Delete(link);
        }
    }

    // A junction needs no special right on Windows; a symbolic link needs Developer Mode or elevation.
    private string Link(string kind, string name, string target)
    {
        var link = Path.Combine(_root, name);
        if (kind == "symlink")
        {
            Directory.CreateSymbolicLink(link, target);
        }
        else
        {
            var start = new ProcessStartInfo("cmd.exe") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "/c", "mklink", "/J", link, target })
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start)!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        _links.Add(link);
        return link;
    }

    private async Task AssertRefused(string folder, bool fromSetup)
    {
        string[] args = ["write", "--lang", "de", "--age", "preschool", "--genre", "adventure", "--pages", "24"];

        var code = fromSetup
            ? await Run(args, folder, configured: true)
            : await Run([.. args, "--out", folder], Drafts, configured: true);

        Assert.Equal(2, code);
        Assert.Empty(_writer.Outlines);
        Assert.Empty(Files(Library));
        Assert.Empty(Files(Variants));
        Assert.Empty(Files(Drafts));
        Assert.NotEqual("", _err.ToString());
    }

    // R1: the link leads to the library, to the variants, or above them.
    [Theory]
    [MemberData(nameof(LinkCases))]
    public async Task Write_OutputThroughLinkIntoLibraryOrVariants_ExitsTwo(
        string kind, string target, string below, bool fromSetup)
    {
        var link = Link(kind, "shortcut", Path.Combine(_root, target));

        await AssertRefused(
            below.Length == 0 ? link : Path.Combine(link, below.Replace('/', Path.DirectorySeparatorChar)), fromSetup);
    }

    // Symbolic links run everywhere. Junctions exist on Windows only.
    public static TheoryData<string, string, string, bool> LinkCases()
    {
        string[] kinds = OperatingSystem.IsWindows() ? ["symlink", "junction"] : ["symlink"];
        var cases = new TheoryData<string, string, string, bool>();
        foreach (var kind in kinds)
        {
            cases.Add(kind, "story-library", "", false);
            cases.Add(kind, "story-library", "", true);
            cases.Add(kind, "story-library", "new/deeper", false);
            cases.Add(kind, "story-library-variants", "", false);
            cases.Add(kind, "story-library-variants", "de", false);
            cases.Add(kind, "", "story-library", false);
        }

        return cases;
    }

    // R1: device and network forms are refused, wherever they lead.
    [Theory]
    [InlineData(@"\\?\", "story-library")]
    [InlineData(@"\\?\", "story-drafts")]
    [InlineData(@"\\.\", "story-library-variants")]
    [InlineData(@"\\.\", "story-drafts")]
    [InlineData("unc", "story-library")]
    [InlineData("unc", "story-drafts")]
    public async Task Write_DeviceOrUncOutput_ExitsTwo(string form, string name)
    {
        var path = Path.Combine(_root, name);
        var folder = form == "unc" ? $@"\\localhost\{path[0]}$\{path[3..]}" : form + path;

        await AssertRefused(folder, fromSetup: false);
    }

    // R2: a later --resume only accepts the folder in force, so the instruction has to set it.
    [Theory]
    [InlineData("custom")]
    [InlineData("my custom drafts")]
    public async Task Write_FailsAfterOut_ResumeInstructionSetsOutputFolderAndQuotesSpaces(string name)
    {
        var folder = Path.Combine(_root, name);
        var draft = Path.Combine(folder, Stem + ".draft.json");
        _writer.ParagraphError = i => i == 1 ? new HttpRequestException("down") : null;

        var code = await Write("--out", folder);

        Assert.Equal(1, code);
        var text = Console;
        Assert.Matches(ArgumentPattern("--resume ", draft), text);
        var setting = name.Contains(' ')
            ? $"(?:StoryWriter__OutputPath=([\"']){Regex.Escape(folder)}\\1|\"StoryWriter__OutputPath={Regex.Escape(folder)}\")"
            : $"StoryWriter__OutputPath=[\"']?{Regex.Escape(folder)}";
        Assert.Matches(setting, text);
    }

    // R2: the default folder may contain spaces too.
    [Fact]
    public async Task Write_FailsInFolderWithSpaces_ResumePathIsQuoted()
    {
        var folder = Path.Combine(_root, "my drafts");
        _writer.ParagraphError = i => i == 1 ? new HttpRequestException("down") : null;

        var code = await Run(
            ["write", "--lang", "de", "--age", "preschool", "--genre", "adventure", "--pages", "24"],
            folder, configured: true);

        Assert.Equal(1, code);
        Assert.Matches(ArgumentPattern("--resume ", Path.Combine(folder, Stem + ".draft.json")), Console);
    }

    // The value after the prefix, in quotes if it has a space.
    private static string ArgumentPattern(string prefix, string value) => value.Contains(' ')
        ? $"{prefix}([\"']){Regex.Escape(value)}\\1"
        : $"{prefix}[\"']?{Regex.Escape(value)}";

    // R3
    [Theory]
    [InlineData("Events")]
    [InlineData("Characters")]
    [InlineData("Places")]
    public async Task Write_ResumeDraftWithNullEntry_ExitsOne(string list)
    {
        _writer.ParagraphError = i => i == 1 ? new HttpRequestException("down") : null;
        Assert.Equal(1, await Write());
        _writer.ParagraphError = _ => null;
        _writer.Written.Clear();
        var json = JsonNode.Parse(File.ReadAllText(Draft()))!;
        json["Outline"]![list] = new JsonArray((JsonNode?)null);
        File.WriteAllText(Draft(), json.ToJsonString());
        var before = File.ReadAllText(Draft());
        _err.GetStringBuilder().Clear();

        var code = await Run("write", "--resume", Draft());

        Assert.Equal(1, code);
        Assert.Empty(_writer.Written);
        Assert.Contains("Not a readable draft", _err.ToString());
        Assert.Equal(before, File.ReadAllText(Draft()));
    }

    // R5: the real program, because the address is checked where the tool wires the model client.
    [Theory]
    [InlineData("http://ollama.example.invalid:11434")]
    [InlineData("http://192.0.2.1:11434")]
    [InlineData("not a url")]
    public async Task Program_WriteWithNonLocalOllamaUrl_ExitsTwoWithoutCrash(string url)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _root
        };
        foreach (var argument in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "StoryTool.dll"),
            "write", "--lang", "de", "--age", "preschool", "--genre", "adventure", "--pages", "24"
        })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["StoryLibrary__Path"] = Library;
        start.Environment["StoryLibrary__VariantPath"] = Variants;
        start.Environment["StoryWriter__OutputPath"] = Drafts;
        start.Environment["Ollama__BaseUrl"] = url;

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        finally
        {
            if (!process.HasExited) process.Kill(true);
        }

        var text = await output + await error;
        Assert.True(process.ExitCode == 2, $"Exit code {process.ExitCode}: {text}");
        Assert.Contains("Ollama:BaseUrl", text);
        Assert.DoesNotContain("Unhandled exception", text);
        Assert.Empty(Files(Drafts));
    }
}

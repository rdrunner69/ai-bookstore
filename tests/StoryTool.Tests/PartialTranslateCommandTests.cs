using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure;
using AIBookstore.Infrastructure.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace StoryTool.Tests;

/// <summary>#61: translate --allow-partial, and how list and --revalidate treat partial variants.</summary>
public sealed class PartialTranslateCommandTests : IDisposable
{
    private const string Good = "The fox was in the wood and he was looking for the hen with her chicks.";
    private const string Bad = "The owl was in the tree and she was waiting for the night with her eggs.";

    // Refuses everything about the owl until it is told to know owls.
    private sealed class FakeAi : IAiClient
    {
        public bool KnowsOwls { get; set; }

        public Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default)
        {
            using var json = JsonDocument.Parse(data);
            var answers = json.RootElement.GetProperty("paragraphs").EnumerateArray().Select(e => e.GetString()!)
                .Select(text => !KnowsOwls && text.Contains("owl")
                    ? ""
                    : "Und die " + text.Replace("The ", "Der ").Replace("the ", "der ").Replace("and ", "und ")
                        .Replace("was ", "war ").Replace("he ", "er ").Replace("with ", "mit ").Replace("her ", "ihren "));
            return Task.FromResult(JsonSerializer.Serialize(new { translations = answers.ToArray() }));
        }
    }

    private readonly string _root = Directory.CreateTempSubdirectory("partial-").FullName;
    private readonly StringWriter _out = new();
    private readonly StringWriter _err = new();
    private readonly FakeAi _ai = new();
    private readonly ServiceProvider _provider;

    private string Library => Path.Combine(_root, "library");
    private string Variants => Path.Combine(_root, "library-variants");
    private string VariantPath => Path.Combine(Variants, "de", "preschool", "one.txt");

    public PartialTranslateCommandTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStoryCatalog(Library);
        _provider = services.BuildServiceProvider();
        var folder = Directory.CreateDirectory(Path.Combine(Library, "preschool"));
        File.WriteAllText(Path.Combine(folder.FullName, "one.txt"), $"TITLE: The Fox\nAGE: preschool\n---\n{Good}\n\n{Bad}\n");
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

    [Fact]
    public async Task Translate_WithoutAllowPartial_PublishesNothing()
    {
        Assert.Equal(1, await Run("translate", "--all"));

        Assert.False(File.Exists(VariantPath));
    }

    [Fact]
    public async Task Translate_AllowPartial_PublishesAndReportsTheCount()
    {
        Assert.Equal(0, await Run("translate", "--all", "--allow-partial"));

        Assert.Contains("PARTIAL: 2", File.ReadAllText(VariantPath));
        Assert.Contains("1 paragraph(s) left in the original: 2", _out.ToString());
    }

    [Fact]
    public async Task List_PartialVariant_ShowsHowMuchIsLeft()
    {
        await Run("translate", "--all", "--allow-partial");

        await Run("list");

        Assert.Contains("de*~1", _out.ToString());
    }

    [Fact]
    public async Task Revalidate_PartialVariant_Passes()
    {
        await Run("translate", "--all", "--allow-partial");

        Assert.Equal(0, await Run("translate", "--revalidate"));

        Assert.True(File.Exists(VariantPath));
        Assert.Contains("1 passed, 0 deleted", _out.ToString());
    }

    [Fact]
    public async Task Translate_LaterRun_ReplacesAPartialMachineVariant()
    {
        await Run("translate", "--all", "--allow-partial");
        _ai.KnowsOwls = true;

        Assert.Equal(0, await Run("translate", "--all"));

        Assert.DoesNotContain("PARTIAL:", File.ReadAllText(VariantPath));
    }

    [Fact]
    public async Task Translate_AllowPartialAgain_SkipsAPartialVariantUnlessItsKeyIsNamed()
    {
        await Run("translate", "--all", "--allow-partial");
        _ai.KnowsOwls = true;

        await Run("translate", "--all", "--allow-partial");
        Assert.Contains("PARTIAL:", File.ReadAllText(VariantPath));

        await Run("translate", "--key", "preschool/one", "--allow-partial");
        Assert.DoesNotContain("PARTIAL:", File.ReadAllText(VariantPath));
    }

    [Fact]
    public async Task Translate_ReviewedPartialVariant_IsNeverReplaced()
    {
        await Run("translate", "--all", "--allow-partial");
        var reviewed = File.ReadAllText(VariantPath).Replace("TRANSLATION: machine", "TRANSLATION: reviewed");
        File.WriteAllText(VariantPath, reviewed);
        _ai.KnowsOwls = true;

        await Run("translate", "--all");
        await Run("translate", "--key", "preschool/one", "--allow-partial");

        Assert.Equal(reviewed, File.ReadAllText(VariantPath));
    }

    [Fact]
    public async Task Translate_AllowPartialWithRevalidate_ExitsTwo()
    {
        Assert.Equal(2, await Run("translate", "--revalidate", "--allow-partial"));
    }
}

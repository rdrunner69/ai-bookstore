using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>#61: variants sit beside the library and are as protected as the stories.</summary>
public sealed class StoryVariantCatalogTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("variants-").FullName;
    private readonly List<ServiceProvider> _providers = [];

    public void Dispose()
    {
        _providers.ForEach(p => p.Dispose());
        Directory.Delete(_root, true);
    }

    private IStoryCatalog Catalog(bool templates = false, bool allowDrafts = false, string templateFolder = "templates")
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStoryCatalog(
            Path.Combine(_root, "library"),
            templates ? Path.Combine(_root, templateFolder) : null,
            allowDrafts);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider.GetRequiredService<IStoryCatalog>();
    }

    private void Write(string path, string title, string extra = "")
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, $"TITLE: {title}\nAGE: preschool\n{extra}---\nText.\n");
    }

    [Fact]
    public async Task Variant_IsReadFromTheSiblingFolderAndNeverListed()
    {
        Write("library/preschool/fox.txt", "Fox");
        Write("library-variants/de/preschool/fox.txt", "Fuchs", "LANGUAGE: de\n");
        var catalog = Catalog();

        var variant = await catalog.ReadVariantAsync("preschool/fox", "de");

        Assert.Equal("Fuchs", variant?.Title);
        Assert.Equal("preschool/fox", Assert.Single(await catalog.ListAsync(null)).Id);
    }

    [Theory]
    [InlineData("preschool/fox", "fr")]
    [InlineData("preschool/fox", "..")]
    [InlineData("preschool/owl", "de")]
    [InlineData("../library/preschool/fox", "de")]
    [InlineData("preschool/gone", "de")]
    public async Task Variant_UnknownLanguageStoryOrUnsafeId_IsNull(string id, string language)
    {
        Write("library/preschool/fox.txt", "Fox");
        Write("library/preschool/owl.txt", "Owl");
        Write("library-variants/de/preschool/fox.txt", "Fuchs", "LANGUAGE: de\n");
        Write("library-variants/de/preschool/gone.txt", "Weg", "LANGUAGE: de\n");

        Assert.Null(await Catalog().ReadVariantAsync(id, language));
    }

    [Fact]
    public async Task Variant_Broken_IsNull()
    {
        Write("library/preschool/fox.txt", "Fox");
        Directory.CreateDirectory(Path.Combine(_root, "library-variants/de/preschool"));
        File.WriteAllText(Path.Combine(_root, "library-variants/de/preschool/fox.txt"), "no header");

        Assert.Null(await Catalog().ReadVariantAsync("preschool/fox", "de"));
    }

    [Fact]
    public async Task Variant_OfADraft_IsOnlyReadWhenDraftsAreAllowed()
    {
        Write("templates-draft/preschool/play.txt", "Play", "KIND: template\n");
        Write("templates-draft-variants/de/preschool/play.txt", "Spiel", "KIND: template\nLANGUAGE: de\n");

        Assert.Null(await Catalog(true, false, "templates-draft").ReadVariantAsync("preschool/play", "de"));
        Assert.NotNull(await Catalog(true, true, "templates-draft").ReadVariantAsync("preschool/play", "de"));
    }

    [Fact]
    public async Task Variant_FolderLeadingIntoDrafts_IsHidden()
    {
        Write("library/preschool/fox.txt", "Fox");
        Write("templates-draft/preschool/fox.txt", "Geheim", "LANGUAGE: de\n");
        Directory.CreateDirectory(Path.Combine(_root, "library-variants"));
        Directory.CreateSymbolicLink(Path.Combine(_root, "library-variants", "de"), Path.Combine(_root, "templates-draft"));

        Assert.Null(await Catalog().ReadVariantAsync("preschool/fox", "de"));
    }

    [Fact]
    public async Task Variant_LinkLeavingTheVariantFolder_IsNotFollowed()
    {
        Write("library/preschool/fox.txt", "Fox");
        Write("outside/preschool/fox.txt", "Fremd", "LANGUAGE: de\n");
        Directory.CreateDirectory(Path.Combine(_root, "library-variants"));
        Directory.CreateSymbolicLink(Path.Combine(_root, "library-variants", "de"), Path.Combine(_root, "outside"));

        Assert.Null(await Catalog().ReadVariantAsync("preschool/fox", "de"));
    }

    [Fact]
    public async Task Variant_OfAStoryReplacedByATemplate_ComesFromTheTemplateVariants()
    {
        Write("library/preschool/fox.txt", "Fox");
        Write("library-variants/de/preschool/fox.txt", "Fuchs", "LANGUAGE: de\n");
        Write("templates/preschool/fox.txt", "Fox {name}", "KIND: template\n");
        var catalog = Catalog(true);

        Assert.Null(await catalog.ReadVariantAsync("preschool/fox", "de"));

        Write("templates-variants/de/preschool/fox.txt", "Fuchs {name}", "KIND: template\nLANGUAGE: de\n");
        Assert.Equal("Fuchs {name}", (await catalog.ReadVariantAsync("preschool/fox", "de"))?.Title);
    }
}

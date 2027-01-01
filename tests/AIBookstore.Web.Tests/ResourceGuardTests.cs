using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AIBookstore.Web.Tests;

/// <summary>S1 T4 (#46): guards over the .resx files in src (neutral = German, .en = English).</summary>
public class ResourceGuardTests
{
    private static string Source() => Path.Combine(RepositoryRoot.Path, "src");

    private static string[] ResxFiles() => Directory
        .EnumerateFiles(Source(), "*.resx", SearchOption.AllDirectories)
        .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]"))
        .Order(StringComparer.Ordinal)
        .ToArray();

    private static string[] Neutral() => ResxFiles()
        .Where(f => !f.EndsWith(".en.resx", StringComparison.OrdinalIgnoreCase)).ToArray();

    private static string English(string neutral) => neutral[..^".resx".Length] + ".en.resx";

    private static List<KeyValuePair<string, string>> Entries(string file) => XDocument.Load(file).Root!
        .Elements("data")
        .Select(d => KeyValuePair.Create((string)d.Attribute("name")!, (string?)d.Element("value") ?? ""))
        .ToList();

    private static string Placeholders(string value) => string.Join(",", Regex
        .Matches(value.Replace("{{", "").Replace("}}", ""), @"\{(\d+)[^{}]*\}")
        .Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));

    private static void AssertResourcesExist() => Assert.True(
        Neutral().Any(f => f.EndsWith(Path.Combine("AIBookstore.Web", "Resources", "Shared.resx"))),
        "src/AIBookstore.Web/Resources/Shared.resx is missing.");

    // S1 T4
    [Fact]
    public void Resx_EveryFile_HasItsGermanAndEnglishPartner()
    {
        AssertResourcesExist();
        var all = ResxFiles();

        var expected = Neutral().SelectMany(n => new[] { n, English(n) }).Order(StringComparer.Ordinal);

        Assert.Equal(expected, all);
    }

    // S1 T4
    [Fact]
    public void Resx_GermanAndEnglish_HaveTheSameKeysWithoutDuplicates()
    {
        AssertResourcesExist();
        foreach (var file in Neutral())
        {
            var german = Entries(file).Select(e => e.Key).Order(StringComparer.Ordinal).ToArray();
            var english = Entries(English(file)).Select(e => e.Key).Order(StringComparer.Ordinal).ToArray();

            Assert.NotEmpty(german);
            Assert.Equal(german.Distinct(), german);
            Assert.Equal(german, english);
        }
    }

    // S1 T4
    [Fact]
    public void Resx_EveryValue_IsNotEmpty()
    {
        AssertResourcesExist();

        var empty = ResxFiles().SelectMany(f => Entries(f)
            .Where(e => string.IsNullOrWhiteSpace(e.Value))
            .Select(e => $"{Path.GetFileName(f)}: {e.Key}"));

        Assert.Empty(empty);
    }

    // S1 T4
    [Fact]
    public void Resx_GermanAndEnglish_UseTheSamePlaceholders()
    {
        AssertResourcesExist();
        var different = new List<string>();
        foreach (var file in Neutral())
        {
            var english = Entries(English(file)).ToDictionary(e => e.Key, e => e.Value);
            different.AddRange(Entries(file)
                .Where(e => !english.TryGetValue(e.Key, out var en) || Placeholders(en) != Placeholders(e.Value))
                .Select(e => $"{Path.GetFileName(file)}: {e.Key}"));
        }

        Assert.Empty(different);
    }
}

internal static class RepositoryRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(System.IO.Path.Combine(folder.FullName, "AIBookstore.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new DirectoryNotFoundException("AIBookstore.sln not found.");
    }
}

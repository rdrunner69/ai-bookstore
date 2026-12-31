using AIBookstore.Application.Logging;
using AIBookstore.Infrastructure.Stories;

namespace AIBookstore.Infrastructure.Tests;

public sealed class FileStoryCatalogTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "catalog-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly RecordingLog _log = new();

    public FileStoryCatalogTests()
    {
        _root = Path.Combine(_temp, "library");
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private FileStoryCatalog Catalog() => new(_root, _log);

    private static string Story(string title, string age, string extra = "") =>
        $"TITLE: {title}\nTAGS: {age}\nAGE: {age}\n{extra}---\nA fox ran.\n";

    private string Write(string relativePath, string content)
    {
        var path = Path.Combine(_temp, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    // T8
    [Fact]
    public async Task ListAsync_NoFilter_ReturnsAllStoriesWithInfo()
    {
        Write("library/preschool/story-1.txt", Story("The Fox", "preschool"));
        Write("library/class1-4/story-2.txt", Story("The Owl", "class1-4", "KIND: template\n"));

        var stories = await Catalog().ListAsync(null);

        Assert.Collection(
            stories.OrderBy(s => s.Id, StringComparer.Ordinal),
            s => Assert.Equal(("class1-4/story-2", "The Owl", "class1-4", true), (s.Id, s.Title, s.AgeGroup, s.IsTemplate)),
            s => Assert.Equal(("preschool/story-1", "The Fox", "preschool", false), (s.Id, s.Title, s.AgeGroup, s.IsTemplate)));
        Assert.Empty(_log.Warnings);
    }

    // T8
    [Fact]
    public async Task ListAsync_AgeGroup_ReturnsOnlyThatGroup()
    {
        Write("library/preschool/story-1.txt", Story("The Fox", "preschool"));
        Write("library/class1-4/story-2.txt", Story("The Owl", "class1-4"));

        var only = Assert.Single(await Catalog().ListAsync("class1-4"));

        Assert.Equal("class1-4/story-2", only.Id);
    }

    // T8
    [Fact]
    public async Task ListAsync_BadFile_SkipsItAndLogsOneWarning()
    {
        Write("library/preschool/story-1.txt", Story("The Fox", "preschool"));
        Write("library/preschool/bad-story.txt", "no header at all\n");

        var only = Assert.Single(await Catalog().ListAsync(null));

        Assert.Equal("preschool/story-1", only.Id);
        var warning = Assert.Single(_log.Warnings);
        Assert.Contains("bad-story", warning);
        Assert.Empty(_log.Errors);
    }

    // T8
    [Fact]
    public async Task ReadAsync_KnownId_ReturnsRawFileText()
    {
        var content = Story("The Fox", "preschool");
        Write("library/preschool/story-1.txt", content);

        var text = await Catalog().ReadAsync("preschool/story-1");

        Assert.Equal(content, text);
    }

    // T8
    [Fact]
    public async Task ReadAsync_UnknownId_ReturnsNull()
    {
        var content = Story("The Fox", "preschool");
        Write("library/preschool/story-1.txt", content);
        var catalog = Catalog();

        Assert.Equal(content, await catalog.ReadAsync("preschool/story-1"));
        Assert.Null(await catalog.ReadAsync("preschool/story-99"));
    }

    // T8: the target files exist, so only the root check can produce null.
    [Theory]
    [InlineData("../outside/secret")]
    [InlineData("preschool/../../outside/secret")]
    [InlineData("../library-other/secret")]
    [InlineData("ABSOLUTE")]
    public async Task ReadAsync_IdOutsideRoot_ReturnsNull(string storyId)
    {
        var content = Story("The Fox", "preschool");
        Write("library/preschool/story-1.txt", content);
        var secret = Write("outside/secret.txt", Story("Secret", "preschool"));
        Write("library-other/secret.txt", Story("Secret", "preschool"));
        if (storyId == "ABSOLUTE")
        {
            storyId = secret[..^".txt".Length];
        }

        var catalog = Catalog();

        Assert.Equal(content, await catalog.ReadAsync("preschool/story-1"));
        Assert.Null(await catalog.ReadAsync(storyId));
    }

    private sealed class RecordingLog : ILogService<FileStoryCatalog>
    {
        public List<string> Warnings { get; } = new();
        public List<string> Errors { get; } = new();

        public void Trace(string messageTemplate, params object?[] args) { }
        public void Debug(string messageTemplate, params object?[] args) { }
        public void Info(string messageTemplate, params object?[] args) { }

        public void Warning(string messageTemplate, params object?[] args) =>
            Warnings.Add(messageTemplate + " | " + string.Join(" | ", args));

        public void Error(Exception? exception, string messageTemplate, params object?[] args) =>
            Errors.Add(messageTemplate);
    }
}

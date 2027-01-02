using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;

namespace StoryTool.Tests;

/// <summary>#90: write --provider claude --model name. Both writers are fakes.</summary>
public sealed partial class WriteCommandTests
{
    private readonly FakeWriter _paid = new();
    private readonly List<string> _models = [];
    private Func<string, IStoryWriter>? _claude;

    private void SetUpClaude() => _claude = model =>
    {
        _models.Add(model);
        return _paid;
    };

    private Task<int> WriteWithClaude() => Write("--provider", "claude", "--model", "claude-sonnet-5-6");

    [Fact]
    public async Task Write_ProviderClaude_UsesTheClaudeWriterWithTheModel()
    {
        SetUpClaude();

        var code = await WriteWithClaude();

        Assert.Equal(0, code);
        Assert.Equal(["claude-sonnet-5-6"], _models);
        Assert.Single(_paid.Outlines);
        Assert.Empty(_writer.Outlines);
        Assert.Contains("Model: claude-sonnet-5-6 (Anthropic API, paid)", _out.ToString());
    }

    [Theory]
    [InlineData]
    [InlineData("--provider", "ollama")]
    public async Task Write_NoClaudeProvider_StaysLocal(params string[] provider)
    {
        SetUpClaude();

        var code = await Write(provider);

        Assert.Equal(0, code);
        Assert.Empty(_models);
        Assert.Single(_writer.Outlines);
    }

    [Theory]
    [InlineData("--provider", "claude")]
    [InlineData("--model", "claude-sonnet-5-6")]
    [InlineData("--provider", "ollama", "--model", "claude-sonnet-5-6")]
    [InlineData("--provider", "openai", "--model", "x")]
    public async Task Write_ProviderAndModelMismatch_ExitsTwoWithoutWriting(params string[] options)
    {
        SetUpClaude();

        var code = await Write(options);

        Assert.Equal(2, code);
        Assert.Empty(_models);
        Assert.Empty(_writer.Outlines);
    }

    [Fact]
    public async Task Write_ClaudeNotSetUp_ExitsTwoWithTheReason()
    {
        _claude = _ => throw new ArgumentException("No API key.");

        var code = await WriteWithClaude();

        Assert.Equal(2, code);
        Assert.Contains("No API key.", _err.ToString());
        Assert.Empty(_writer.Outlines);
    }

    [Fact]
    public async Task Write_ClaudeUsageLimit_ExitsOneAndResumeKeepsTheProvider()
    {
        SetUpClaude();
        _paid.ParagraphError = _ => new AiProviderException(AiProviderError.UsageLimit, "limit reached");

        var code = await WriteWithClaude();

        Assert.Equal(1, code);
        Assert.Contains("limit reached", _err.ToString());
        Assert.Contains("--provider claude --model claude-sonnet-5-6", _err.ToString());
    }

    [Fact]
    public async Task Write_ResumeWithClaude_ContinuesOnClaude()
    {
        SetUpClaude();
        _paid.ParagraphError = _ => new AiProviderException(AiProviderError.UsageLimit, "limit reached");
        await WriteWithClaude();
        _paid.ParagraphError = _ => null;

        var code = await Run("write", "--resume", Draft(), "--provider", "claude", "--model", "claude-sonnet-5-6");

        Assert.Equal(0, code);
        Assert.Single(_paid.Outlines);
        Assert.Empty(_writer.Written);
    }
}

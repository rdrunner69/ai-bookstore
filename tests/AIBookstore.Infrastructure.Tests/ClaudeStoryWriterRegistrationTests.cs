using AIBookstore.Application.Writing;
using AIBookstore.Infrastructure.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Infrastructure.Tests;

/// <summary>#90: the story writer on the Anthropic API.</summary>
public sealed class ClaudeStoryWriterRegistrationTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value))
        .Build();

    [Theory]
    [InlineData("Anthropic:ApiKey")]
    [InlineData("ANTHROPIC_API_KEY")]
    public async Task AddClaudeStoryWriter_KeyConfigured_ResolvesWriterOnTheApi(string key)
    {
        var services = new ServiceCollection();
        services.AddClaudeStoryWriter(Config((key, "test-key-not-real")), "claude-sonnet-5-6");
        await using var provider = services.BuildServiceProvider();

        Assert.IsType<StoryWriter>(provider.GetRequiredService<IStoryWriter>());
        Assert.IsType<AnthropicAiClient>(provider.GetRequiredService<AIBookstore.Application.Stories.IAiClient>());
    }

    [Theory]
    [InlineData("", "claude-sonnet-5-6")]
    [InlineData("test-key-not-real", "sonnet")]
    [InlineData("test-key-not-real", "claude-x y")]
    public void AddClaudeStoryWriter_NoKeyOrNotAModelId_Throws(string key, string model)
    {
        Assert.Throws<ArgumentException>(
            () => new ServiceCollection().AddClaudeStoryWriter(Config(("Anthropic:ApiKey", key)), model));
    }
}

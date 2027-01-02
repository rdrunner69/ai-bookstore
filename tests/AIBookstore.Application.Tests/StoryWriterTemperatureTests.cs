using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;

namespace AIBookstore.Application.Tests;

/// <summary>#90: a model that takes no temperature.</summary>
public sealed class StoryWriterTemperatureTests
{
    // Keeps the interface's CompleteJsonAtAsync, which refuses any temperature but 0.
    private sealed class FixedClient : IAiClient
    {
        public int Calls { get; private set; }
        public bool AcceptsTemperature => false;

        public Task<string> CompleteJsonAsync(
            string instruction, string data, string schema, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult("not json");
        }
    }

    private sealed class Genres : IStoryGenreCatalog
    {
        IReadOnlyList<GenreDefinition> IStoryGenreCatalog.Genres =>
            [new("adventure", ["preschool"], [], "g")];

        public IReadOnlyList<string> Interests => [];
    }

    [Fact]
    public async Task CreateOutlineAsync_ClientWithoutTemperature_CallsItWithNone()
    {
        var client = new FixedClient();
        var writer = new StoryWriter(client, new Genres());

        var error = await Record.ExceptionAsync(
            () => writer.CreateOutlineAsync(new("en", "preschool", "adventure", 32, [])));

        Assert.IsType<StoryWritingException>(error);
        Assert.Equal(2, client.Calls);
    }
}

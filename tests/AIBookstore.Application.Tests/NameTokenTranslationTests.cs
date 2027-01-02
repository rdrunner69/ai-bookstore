using System.Text.Json;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>#56 order design section 6: the translator must not alter the name token.</summary>
public class NameTokenTranslationTests
{
    // Answers whatever is asked for: "Fox" is the title, anything else is the body.
    private sealed class FakeAi(string title, string body) : IAiClient
    {
        public Task<string> CompleteJsonAsync(
            string instruction, string data, string schema, CancellationToken ct = default)
        {
            using var json = JsonDocument.Parse(data);
            var translations = json.RootElement.GetProperty("paragraphs").EnumerateArray()
                .Select(p => p.GetString() == "Fox" ? title : body).ToArray();
            return Task.FromResult(JsonSerializer.Serialize(new { translations }));
        }
    }

    [Theory]
    [InlineData("de", "{name} sat down today.", "Der Fox", "{name}s setzte sich heute.")]
    [InlineData("de", "{name} sat down today.", "Der Fox", "{name}\u2019 Hut ist rot.")]
    [InlineData("de", "{name} sat down today.", "Der Fox", "{name}' Hut ist rot.")]
    [InlineData("en", "{name} setzte sich heute.", "The Fox", "{name}s sat down today.")]
    public async Task TranslateAsync_AlteredNameToken_IsRefused(
        string language, string source, string title, string answer)
    {
        var from = language == "de" ? "en" : "de";
        var file = $"TITLE: Fox\nAGE: class1-4\nKIND: template\nLANGUAGE: {from}\n---\n{source}\n";

        var error = await Assert.ThrowsAsync<StoryTranslationException>(
            () => new StoryTranslator(new FakeAi(title, answer)).TranslateAsync(file, language));

        Assert.Equal(TranslationFailure.TokensChanged, error.Reason);
    }
}

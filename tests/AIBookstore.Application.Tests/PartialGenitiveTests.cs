using System.Text.Json;
using AIBookstore.Application.Stories;
using Xunit;

namespace AIBookstore.Application.Tests;

/// <summary>#61 review: English left in a German template may keep its "{name}'s".</summary>
public class PartialGenitiveTests
{
    private const string Good = "The fox was in the wood and he was looking for the hen with her chicks.";
    private const string Bad = "The owl was in the tree and she was waiting for {name}'s eggs at night.";
    private const string German = "Der Fuchs war im Wald und er suchte die Henne mit ihren Küken.";

    // Answers in German, except about the owl, which comes back empty.
    private sealed class FakeAi : IAiClient
    {
        public Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default)
        {
            using var json = JsonDocument.Parse(data);
            var translations = json.RootElement.GetProperty("paragraphs").EnumerateArray()
                .Select(e => e.GetString()!)
                .Select(text => text.Contains("owl", StringComparison.OrdinalIgnoreCase) ? ""
                    : text == "The Fox" ? "Der Fuchs" : German)
                .ToArray();
            return Task.FromResult(JsonSerializer.Serialize(new { translations }));
        }
    }

    private static string Story(string title, string body) =>
        $"TITLE: {title}\nAGE: preschool\nKIND: template\n---\n{body}";

    [Theory]
    [InlineData("The Fox", Good + "\n\n" + Bad, 2)]
    [InlineData("{name}'s Owl", Good, 0)]
    public async Task TranslateAsync_RefusedPartWithNameGenitive_KeepsItInEnglish(string title, string body, int kept)
    {
        var file = Story(title, body + "\n");

        var text = await new StoryTranslator(new FakeAi()).TranslateAsync(file, "de", allowPartial: true);

        var variant = StoryParser.Parse(text);
        Assert.Equal([kept], variant.Untranslated);
        Assert.Null(StoryTranslator.Validate(StoryParser.Parse(file), variant, "de"));
    }

    [Fact]
    public void Parse_NameGenitiveInATranslatedParagraph_StillThrows()
    {
        var variant = "TITLE: Der Fuchs\nAGE: preschool\nKIND: template\nLANGUAGE: de\nPARTIAL: 2\n---\n"
            + $"Das ist {{name}}'s Ball.\n\n{Bad}\n";

        var error = Assert.Throws<StoryFormatException>(() => StoryParser.Parse(variant));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }
}

using System.Text.Json;
using AIBookstore.Application.Stories;
using Xunit;

namespace AIBookstore.Application.Tests;

/// <summary>#61: a story is translated paragraph by paragraph, and a bad answer is refused.</summary>
public class StoryTranslatorTests
{
    private sealed class FakeAi : IAiClient
    {
        public Func<string[], string[]> Answer { get; set; } = p => p.Select(German).ToArray();

        public string? Raw { get; set; }

        public List<string[]> Requests { get; } = [];

        public Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default)
        {
            using var json = JsonDocument.Parse(data);
            var paragraphs = json.RootElement.GetProperty("paragraphs").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Requests.Add(paragraphs);
            return Task.FromResult(Raw ?? JsonSerializer.Serialize(new { translations = Answer(paragraphs) }));
        }
    }

    // Keeps length and tokens, and reads as German to the stop word check.
    private static string German(string text) =>
        "Und die " + text.Replace("The ", "Der ").Replace("the ", "der ").Replace("and ", "und ")
            .Replace("was ", "war ").Replace("he ", "er ").Replace("with ", "mit ").Replace("her ", "ihren ")
            .Replace("{he|she|they}", "{er|sie|es}");

    private const string Sentence = "The fox was in the wood and he was looking for the hen with her chicks.";

    private static string Story(string body, string? kind = null) =>
        "TITLE: The Fox\nTAGS: a, b\nAGE: preschool\n" + (kind is null ? "" : $"KIND: {kind}\n") + "---\n" + body;

    private static async Task<ParsedStory> Translate(FakeAi ai, string file) =>
        StoryParser.Parse(await new StoryTranslator(ai).TranslateAsync(file, "de"));

    private static async Task<TranslationFailure> Refused(FakeAi ai, string file) =>
        (await Assert.ThrowsAsync<StoryTranslationException>(() => new StoryTranslator(ai).TranslateAsync(file, "de"))).Reason;

    [Fact]
    public async Task Variant_KeepsHeaderAndNamesItselfAMachineTranslation()
    {
        var variant = await Translate(new FakeAi(), Story(Sentence));

        Assert.Equal("Und die Der Fox", variant.Title);
        Assert.Equal(["a", "b"], variant.Tags);
        Assert.Equal("preschool", variant.AgeGroup);
        Assert.Equal("de", variant.Language);
        Assert.False(variant.IsReviewed);
        Assert.False(variant.IsTemplate);
    }

    [Fact]
    public async Task ArtLinesAndPageBreaks_AreKeptAsTheyAreAndNeverSent()
    {
        var ai = new FakeAi();

        var variant = await Translate(ai, Story($"[art: a red fox]\n{Sentence}\n\n[page]\n\n{Sentence}\n"));

        var lines = variant.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["[art: a red fox]", German(Sentence), "[page]", German(Sentence)], lines);
        Assert.DoesNotContain(ai.Requests.SelectMany(r => r), p => p.Contains("[art") || p.Contains("[page"));
    }

    [Fact]
    public async Task LongStory_IsSentInSmallRequests()
    {
        var ai = new FakeAi();
        var body = string.Join("\n\n", Enumerable.Repeat(Sentence, 60)) + "\n\n" + string.Join(' ', Enumerable.Repeat(Sentence, 60));

        var variant = await Translate(ai, Story(body));

        Assert.True(ai.Requests.Count > 5);
        Assert.All(ai.Requests, r => Assert.True(
            r.Sum(p => p.Split(' ').Length) <= StoryTranslator.ChunkWords + 10, "A request is too long."));
        Assert.Equal(61, variant.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task Template_KeepsNameAndWordingTokens()
    {
        var variant = await Translate(new FakeAi(), Story("{name} sat down and {he|she|they} was happy with the day.", "template"));

        Assert.True(variant.IsTemplate);
        Assert.Contains("{name}", variant.Body);
        Assert.Contains("{er|sie|es}", variant.Body);
    }

    // One kind of quotation marks in a book, whatever the model picks per request.
    [Fact]
    public async Task GermanGuillemets_BecomeTheUsualQuotationMarks()
    {
        var ai = new FakeAi { Answer = p => p.Select(x => "\u00BB" + German(x) + "\u00AB").ToArray() };

        var variant = await Translate(ai, Story(Sentence));

        Assert.Equal("\u201E" + German(Sentence) + "\u201C", variant.Body.Trim());
    }

    // Verses come back with their line breaks; a paragraph is one line in the variant.
    [Fact]
    public async Task LineBreaksInAnAnswer_AreJoined()
    {
        var ai = new FakeAi { Answer = p => p.Select(x => German(x).Replace(" wood ", " wood\n")).ToArray() };

        var variant = await Translate(ai, Story(Sentence));

        Assert.Equal(German(Sentence), variant.Body.Trim());
    }

    [Fact]
    public async Task WordingTokens_AreNotCountedAsEnglishText()
    {
        var source = "\"Hello,\" {he|she|they} said. \"We have room on our blanket for you.\"";
        var answer = "\u201EHallo\u201C, sagte {er|sie|es}. \u201EWir haben Platz auf unserer Decke.\u201C";
        var ai = new FakeAi { Answer = p => p.Select(x => x == source ? answer : German(x)).ToArray() };

        var variant = await Translate(ai, Story(source, "template"));

        Assert.Contains(answer, variant.Body);
    }

    [Fact]
    public async Task WordingTokenLeftInTheOldLanguage_IsRefused()
    {
        var ai = new FakeAi { Answer = p => p.Select(German).Select(x => x.Replace("{er|sie|es}", "{he|she|they}")).ToArray() };

        var reason = await Refused(ai, Story("{name} sat down and {he|she|they} was happy.", "template"));

        Assert.Equal(TranslationFailure.Untranslated, reason);
    }

    [Fact]
    public async Task NameWrittenAsAWordingToken_IsPutRight()
    {
        var ai = new FakeAi { Answer = p => p.Select(x => German(x).Replace("{name}", "{name|name|name}")).ToArray() };

        var variant = await Translate(ai, Story("{name} walked over anyway.", "template"));

        Assert.Contains("{name} walked", variant.Body);
    }

    [Theory]
    [InlineData("{name}", "Kim")]
    [InlineData("{he|she|they}", "er")]
    [InlineData("{he|she|they}", "{er|sie}")]
    public async Task LostOrBrokenToken_IsRefused(string token, string replacement)
    {
        var ai = new FakeAi { Answer = p => p.Select(x => German(x.Replace(token, replacement))).ToArray() };

        var reason = await Refused(ai, Story("{name} sat down and {he|she|they} was happy with the day.", "template"));

        Assert.Equal(TranslationFailure.TokensChanged, reason);
    }

    [Theory]
    [InlineData("", TranslationFailure.Empty)]
    [InlineData("Und die.", TranslationFailure.Truncated)]
    [InlineData(Sentence, TranslationFailure.Untranslated)]
    [InlineData("The fox was in the forest and he was searching for the hen with her young.", TranslationFailure.Untranslated)]
    [InlineData("Und die der Fuchs war im Wald und suchte die Henne mit ihren \u5C0F\u9E21.", TranslationFailure.ForeignScript)]
    [InlineData("Und die der Fuchs war im Wald und suchte die Henne.\n[page]\nmit ihren", TranslationFailure.BadAnswer)]
    public async Task BadParagraph_IsRefused(string answer, TranslationFailure expected)
    {
        var ai = new FakeAi { Answer = p => p.Select(x => x == Sentence ? answer : German(x)).ToArray() };

        Assert.Equal(expected, await Refused(ai, Story(Sentence)));
    }

    // The model answers the same way every time, so a refused paragraph is asked for differently.
    [Fact]
    public async Task RefusedParagraph_IsAskedAgainSentenceBySentence()
    {
        var both = Sentence + " " + Sentence;
        var ai = new FakeAi { Answer = p => p.Select(x => x == both ? "" : German(x)).ToArray() };

        var variant = await Translate(ai, Story(both));

        Assert.Equal(German(Sentence) + " " + German(Sentence), variant.Body.Trim());
    }

    // "Was", "die" and "war" are words of both languages and say nothing about either.
    [Theory]
    [InlineData("\"What do you mean by that?\" said Dorothy, sharply.", "\u201EWas meinst du damit?\u201C, fragte Dorothy scharf.")]
    [InlineData("Then what became of all of them after that long night?", "Was wurde nach jener langen Nacht aus ihnen allen?")]
    public async Task GermanThatSharesWordsWithEnglish_IsAccepted(string source, string answer)
    {
        var ai = new FakeAi { Answer = p => p.Select(x => x == source ? answer : German(x)).ToArray() };

        var variant = await Translate(ai, Story(source));

        Assert.Contains(answer, variant.Body);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"translations\":[]}")]
    [InlineData("{\"other\":1}")]
    [InlineData("{\"translations\":[1,2]}")]
    public async Task UnusableAnswer_IsRefused(string raw)
    {
        Assert.Equal(TranslationFailure.BadAnswer, await Refused(new FakeAi { Raw = raw }, Story(Sentence)));
    }

    [Fact]
    public async Task MergedParagraphs_AreAskedAgainOneByOne()
    {
        var ai = new FakeAi { Answer = p => p.Length > 1 ? [German(string.Join(' ', p))] : [German(p[0])] };

        var variant = await Translate(ai, Story($"{Sentence}\n\n{Sentence}\n"));

        Assert.Equal(2, variant.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(4, ai.Requests.Count); // one refused group of three, then title and two paragraphs
    }
}

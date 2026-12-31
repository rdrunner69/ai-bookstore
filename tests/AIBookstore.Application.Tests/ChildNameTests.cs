using System.Text.Json;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

// Invented names only.
public class ChildNameTests
{
    private const string Invented = "Quillon";

    private static ChildName Create(string input)
    {
        Assert.True(ChildName.TryCreate(input, out var name), "a valid name was rejected");
        return name!;
    }

    // T10
    [Theory]
    [InlineData("Mia")]
    [InlineData("A")]
    [InlineData("Zo\u00EB")]                 // accented
    [InlineData("J\u00FCrgen")]
    [InlineData("\u0141ucja")]
    [InlineData("Anna-Lena")]                // hyphen
    [InlineData("O'Brien")]                  // plain apostrophe
    [InlineData("D\u2019Arcy")]              // typographic apostrophe
    [InlineData("Mary Jane")]                // plain space
    [InlineData("Abcdefghijklmnopqrstuvwxyzabcd")] // 30 characters
    [InlineData("q\u0301")]                  // mark after a letter, no composed form
    [InlineData("\u092A\u094D\u0930\u093F\u092F\u093E")] // Hindi, with vowel signs and virama
    public void TryCreate_ValidName_ReturnsTrueAndRevealsIt(string input)
    {
        Assert.Equal(input, Create(input).Reveal());
    }

    // T10
    [Fact]
    public void TryCreate_SurroundingSpaces_AreTrimmed()
    {
        Assert.Equal("Mia", Create("   Mia  ").Reveal());
    }

    // T10: the limit counts characters after trimming.
    [Fact]
    public void TryCreate_ThirtyCharactersWithPadding_IsAccepted()
    {
        var thirty = new string('a', 30);

        Assert.Equal(thirty, Create("  " + thirty + "  ").Reveal());
    }

    // T10
    [Fact]
    public void TryCreate_DecomposedAccent_IsNfcNormalised()
    {
        var name = Create("Zoe\u0308");

        Assert.Equal("Zo\u00EB", name.Reveal(), StringComparer.Ordinal);
    }

    // T10: 60 characters as typed, 30 after NFC.
    [Fact]
    public void TryCreate_LengthLimit_AppliesAfterNfc()
    {
        var decomposed = string.Concat(Enumerable.Repeat("e\u0308", 30));

        Assert.Equal(new string('\u00EB', 30), Create(decomposed).Reveal(), StringComparer.Ordinal);
    }

    // T10
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Abcdefghijklmnopqrstuvwxyzabcde")] // 31 characters
    [InlineData("-")]                               // no letter
    [InlineData("'")]
    [InlineData("- '")]
    [InlineData("Mia2")]
    [InlineData("{name}")]
    [InlineData("Mia{")]
    [InlineData("Mia}")]
    [InlineData("Mia|Max")]
    [InlineData("Mia.")]
    [InlineData("Mia_Lou")]
    [InlineData("<Mia>")]
    [InlineData("Mia\tLou")]                        // only the plain space
    [InlineData("Mia\nLou")]
    [InlineData("Mia\u00A0Lou")]
    [InlineData("Mia \u0301")]                      // lone mark: no letter before it
    public void TryCreate_InvalidName_ReturnsFalseAndNoName(string? input)
    {
        // Control: proves the rejection below is not "rejects everything".
        Assert.Equal("Mia", Create("Mia").Reveal());

        Assert.False(ChildName.TryCreate(input, out var name));
        Assert.Null(name);
    }

    // T11
    [Fact]
    public void ToStringAndInterpolation_NeverContainTheName()
    {
        var name = Create(Invented);

        Assert.Equal(Invented, name.Reveal());
        Assert.Equal("***", name.ToString());
        Assert.Equal("for ***", $"for {name}");
    }

    // T11
    [Fact]
    public void JsonSerialisation_NeverContainsTheName()
    {
        var name = Create(Invented);
        var request = new BookRequest("templates/lantern", name, ChildWording.Girl);

        var nameJson = JsonSerializer.Serialize(name);
        var requestJson = JsonSerializer.Serialize(request);

        Assert.Equal(Invented, name.Reveal());
        Assert.DoesNotContain(Invented, nameJson);
        Assert.Contains("templates/lantern", requestJson);
        Assert.DoesNotContain(Invented, requestJson);
    }

    // T11
    [Fact]
    public void BookRequestToString_NeverContainsTheName()
    {
        var request = new BookRequest("templates/lantern", Create(Invented), ChildWording.Boy);

        var text = request.ToString();

        Assert.Equal(Invented, request.Name.Reveal());
        Assert.Contains("templates/lantern", text);
        Assert.DoesNotContain(Invented, text);
    }
}

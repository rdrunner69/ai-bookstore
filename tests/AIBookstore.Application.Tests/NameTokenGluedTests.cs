using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>#56 order design section 6: glued wording tokens and apostrophe look-alikes.</summary>
public class NameTokenGluedTests
{
    [Theory]
    [InlineData("{name}{s|s|s} hat.", "de")]
    [InlineData("{name}{s|s|s} hat.", "en")]
    [InlineData("{a|a|a}{name} ran.", "en")]
    [InlineData("{name}\u00B4s Hut", "de")]
    [InlineData("{name}` Hut", "de")]
    [InlineData("{name}\u2018s Hut", "de")]
    [InlineData("{name}\u2018 Hut", "de")]
    public void Validate_MisusedNameToken_IsRefused(string body, string language)
    {
        var error = Assert.Throws<StoryFormatException>(() => Personaliser.Validate(body, language));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }

    // U+2018 also closes a German single quote that U+201A opened.
    [Theory]
    [InlineData("\u201AKomm her, {name}\u2018, rief er.", "de")]
    [InlineData("{name} {is|is|are} here.", "de")]
    [InlineData("\u2018Come, {name}\u2019, he said.", "en")]
    public void Validate_NameBeforeQuoteOrWording_IsAccepted(string body, string language) =>
        Personaliser.Validate(body, language);

    // #74 T1: a German quote may wrap onto the next line.
    [Theory]
    [InlineData("\u201AKomm her,\n{name}\u2018, rief er.")]
    [InlineData("\u201AKomm her,\r\n{name}\u2018, rief er.")]
    public void Validate_GermanQuoteWrappedOntoNextLine_IsAccepted(string body) =>
        Assert.Null(Record.Exception(() => Personaliser.Validate(body, "de")));

    // #74: the quote search must not start at every name in a long paragraph.
    [Fact]
    public void Validate_ManyNamesWithoutBlankLines_FinishesInBoundedTime()
    {
        var body = string.Concat(Enumerable.Repeat("{name} ran.\n", 16_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Personaliser.Validate(body, "de");

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Validate took {watch.Elapsed}.");
    }

    // #74 T2: a blank line ends the quote, so U+2018 is an apostrophe again.
    [Theory]
    [InlineData("\u201AKomm her,\n\n{name}\u2018, rief er.")]
    [InlineData("\u201AKomm her,\r\n\r\n{name}\u2018, rief er.")]
    [InlineData("\u201AKomm her,\n \t\n{name}\u2018, rief er.")]
    public void Validate_BlankLineBetweenQuoteAndName_IsRefused(string body)
    {
        var error = Assert.Throws<StoryFormatException>(() => Personaliser.Validate(body, "de"));

        Assert.Equal(StoryFormatReason.BadTemplateToken, error.Reason);
    }
}

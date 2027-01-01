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
}

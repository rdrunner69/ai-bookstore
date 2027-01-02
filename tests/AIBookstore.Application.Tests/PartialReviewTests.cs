using AIBookstore.Application.Stories;
using Xunit;

namespace AIBookstore.Application.Tests;

/// <summary>#61 review: a partial file survives hand work on what it left in English.</summary>
public class PartialReviewTests
{
    private const string Good = "The fox was in the wood and he was looking for the hen with her chicks.";
    private const string Bad = "The owl was in the tree and she was waiting for the night with her eggs.";
    private const string German = "Der Fuchs war im Wald und er suchte die Henne mit ihren Küken.";
    private const string Hand = "Die Eule saß im Baum und sie wartete mit ihren Eiern auf die Nacht.";

    private static TranslationFailure? Validate(string title, string second, string partial)
    {
        var source = StoryParser.Parse($"TITLE: The Fox\nAGE: preschool\n---\n{Good}\n\n{Bad}\n");
        var variant = StoryParser.Parse(
            $"TITLE: {title}\nAGE: preschool\nLANGUAGE: de\nPARTIAL: {partial}\n---\n{German}\n\n{second}\n");
        return StoryTranslator.Validate(source, variant, "de");
    }

    [Fact]
    public void Validate_EnglishParagraphTranslatedByHand_Passes() =>
        Assert.Null(Validate("Der Fuchs", Hand, "2"));

    [Fact]
    public void Validate_EnglishTitleTranslatedByHand_Passes() =>
        Assert.Null(Validate("Der Fuchs", Bad, "0,2"));

    [Fact]
    public void Validate_MarkedParagraphEditedButStillEnglish_Fails() =>
        Assert.Equal(TranslationFailure.BadAnswer, Validate("Der Fuchs", Bad.Replace("eggs", "nest"), "2"));
}

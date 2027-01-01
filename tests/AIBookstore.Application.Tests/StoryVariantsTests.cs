using AIBookstore.Application.Stories;
using Xunit;

namespace AIBookstore.Application.Tests;

/// <summary>#61: which text a reader of one language gets.</summary>
public class StoryVariantsTests
{
    private static readonly ParsedStory Original = new("The Fox", ["a"], "preschool", "{name} ran.") { IsTemplate = true };

    private static ParsedStory Variant(string body = "{name} lief.") =>
        new("Der Fuchs", [], "preschool", body) { IsTemplate = true, Language = "de" };

    [Fact]
    public void SameLanguage_IsTheOriginal()
    {
        var picked = StoryVariants.Pick(Original, Variant(), "en");

        Assert.Equal(StoryTranslation.Original, picked.Translation);
        Assert.Same(Original, picked.Story);
    }

    [Fact]
    public void NoVariant_FallsBackToTheOriginal()
    {
        var picked = StoryVariants.Pick(Original, null, "de");

        Assert.Equal(StoryTranslation.Fallback, picked.Translation);
        Assert.Same(Original, picked.Story);
    }

    [Theory]
    [InlineData(false, StoryTranslation.Machine)]
    [InlineData(true, StoryTranslation.Reviewed)]
    public void Variant_IsUsedWithTheTagsOfTheOriginal(bool reviewed, StoryTranslation expected)
    {
        var picked = StoryVariants.Pick(Original, Variant() with { IsReviewed = reviewed }, "de");

        Assert.Equal(expected, picked.Translation);
        Assert.Equal("Der Fuchs", picked.Story.Title);
        Assert.Equal(["a"], picked.Story.Tags);
    }

    public static TheoryData<ParsedStory> Unfit => new()
    {
        Variant() with { AgeGroup = "class1-4" },
        Variant() with { IsTemplate = false },
        Variant() with { Language = "en" },
        Variant("Mia lief.")
    };

    [Theory]
    [MemberData(nameof(Unfit))]
    public void VariantThatDoesNotMatch_IsNotUsed(ParsedStory variant)
    {
        Assert.Equal(StoryTranslation.Fallback, StoryVariants.Pick(Original, variant, "de").Translation);
    }

    // M3: a variant knows which text it was made from.
    [Fact]
    public void VariantOfTheCurrentText_IsUsed()
    {
        var variant = Variant() with { SourceHash = StoryVariants.SourceHash(Original) };

        Assert.Equal(StoryTranslation.Machine, StoryVariants.Pick(Original, variant, "de").Translation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VariantOfAnEarlierText_FallsBack(bool reviewed)
    {
        var variant = Variant() with { SourceHash = StoryVariants.SourceHash(Original), IsReviewed = reviewed };
        var edited = Original with { Body = "{name} ran home." };

        Assert.Equal(StoryTranslation.Fallback, StoryVariants.Pick(edited, variant, "de").Translation);
    }
}

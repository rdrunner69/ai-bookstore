using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Books;
using Microsoft.Extensions.DependencyInjection;

namespace AIBookstore.Web.Tests;

/// <summary>#68 S3: the running application provides the book services, and books carry their printed texts.</summary>
public class BookRegistrationTests
{
    private static BookSource Source(string dedicationKey, StoryTranslation translation, string language) => new(
        StoryParser.Parse(
            $"TITLE: The Fox\nTAGS: preschool\nAGE: preschool\nLANGUAGE: {language}\n---\nThe fox ran home.\n\n" + StoreTestSite.Body(14, 35)),
        "preschool/fox",
        IsDraft: false,
        Child: null,
        dedicationKey,
        translation);

    private static BookDocument Build(WebTestHost host, BookSource source)
    {
        var builder = host.Services.GetService<IBookDocumentBuilder>();
        Assert.True(builder is not null, "IBookDocumentBuilder is not registered.");
        var result = builder!.Build(source);
        Assert.Null(result.Failure);
        return result.Document!;
    }

    // S2 gap
    [Fact]
    public void Services_BookTextSource_IsRegisteredAndReturnsTheBookLanguage()
    {
        using var site = new StoreTestSite();
        var host = site.Open(english: true);

        var source = host.Services.GetService<IBookTextSource>();

        Assert.True(source is not null, "IBookTextSource is not registered.");
        Assert.Equal(
            "Für dich, mit ganz viel Liebe.",
            source!.For("de", "love", StoryTranslation.Original).Dedication);
    }

    // S2 gap
    [Theory]
    [InlineData("de", "Für dich, mit ganz viel Liebe.")]
    [InlineData("en", null)]
    public void Build_ChosenDedication_DedicationPageShowsItInTheBookLanguage(string language, string? german)
    {
        using var site = new StoreTestSite();
        var host = site.Open(english: language == "de");
        var expected = german ?? new ResxBookTextSource().For(language, "love", StoryTranslation.Original).Dedication!;

        var document = Build(host, Source("love", StoryTranslation.Original, language));

        var dedication = Assert.Single(document.Pages, p => p.Kind == BookPageKind.Dedication);
        Assert.Equal([expected], dedication.Paragraphs);
    }

    // S2 gap
    [Fact]
    public void Build_NoDedication_DedicationPageStaysEmptyAndEndPageHoldsTheImprint()
    {
        using var site = new StoreTestSite();
        var host = site.Open();

        var document = Build(host, Source(string.Empty, StoryTranslation.Machine, "de"));

        Assert.Empty(Assert.Single(document.Pages, p => p.Kind == BookPageKind.Dedication).Paragraphs);
        var end = document.Pages[^1];
        Assert.Equal(BookPageKind.End, end.Kind);
        Assert.Equal(new ResxBookTextSource().For("de", string.Empty, StoryTranslation.Machine).Imprint, end.Paragraphs);
    }
}

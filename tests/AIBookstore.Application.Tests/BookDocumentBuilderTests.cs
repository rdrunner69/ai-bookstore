using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>#68 book-preview design, slice S1, tests 1 to 8.</summary>
public sealed class BookDocumentBuilderTests
{
    // Distinct words, so that moved or repeated text is noticed.
    private static string Paragraph(int page, int words) =>
        string.Join(' ', Enumerable.Range(1, words).Select(w => $"w{page}x{w}")) + ".";

    private static ParsedStory Story(
        string age, int paragraphs, int wordsEach, string language = "en") =>
        new("The Long Walk", [], age,
            string.Join("\n\n", Enumerable.Range(1, paragraphs).Select(p => Paragraph(p, wordsEach))))
        {
            Language = language
        };

    private static ParsedStory Template(string body) =>
        new("{name} and the Little Lantern", [], "preschool", body) { IsTemplate = true };

    // 40 words each, the preschool page limit, with the name in every paragraph.
    private static ParsedStory NameHeavyTemplate() =>
        Template(string.Join("\n\n", Enumerable.Range(1, 14).Select(p =>
            string.Join(' ', Enumerable.Range(1, 20).Select(w => $"{{name}} w{p}x{w}")) + ".")));

    private static ParsedStory ShortTemplate() => Template(
        "{name} found a lantern in the snow. {He is|She is|They are} very brave.\n\n[page]\n\n"
        + "The owl asked {name} to carry {his|her|their} lamp home through the quiet wood.\n\n[page]\n\n"
        + "At the door, {he|she|they} smiled at the owl and said good night to every star above "
        + "the hill where the small house stood waiting for them." + Filler());

    // Enough text after it for a 32 page preschool book.
    private static string Filler() => "\n\n" + string.Join("\n\n", Enumerable.Range(20, 14).Select(p => Paragraph(p, 35)));

    private static ChildName Name(string value)
    {
        Assert.True(ChildName.TryCreate(value, out var name));
        return name!;
    }

    private static IReadOnlyList<string> Paragraphs(ParsedStory story) =>
        StoryCleaner.Clean(story.Body, story.Title).Paragraphs;

    // What the planner says about the text as written, tokens included.
    private static BookPlan Plan(ParsedStory story)
    {
        var size = BookSizes.Automatic(Paragraphs(story), story.AgeGroup, story.Language);
        Assert.NotNull(size);
        return BookPlanner.Plan(Paragraphs(story), story.AgeGroup, story.Language, size!.Value);
    }

    // T1
    [Theory]
    [InlineData("age11-14", 15, 150, 32)]
    [InlineData("class1-4", 29, 90, 32)]
    public void Build_ValidStory_ReturnsExactlyTheAutomaticSizeNumberedFromOne(
        string age, int paragraphs, int words, int size)
    {
        var story = Story(age, paragraphs, words);
        Assert.Equal(size, BookSizes.Automatic(Paragraphs(story), age, "en"));

        var document = BookSeam.Document(BookSeam.Build(story, "class1-4/long-walk", isDraft: true));

        Assert.Equal(Enumerable.Range(1, size), BookSeam.Sheets(document).Select(s => s.Number));
        Assert.Equal("The Long Walk", BookSeam.Get(document, "Title"));
        Assert.Equal("en", BookSeam.Get(document, "Language"));
        Assert.Equal(age, BookSeam.Get(document, "AgeGroup"));
        Assert.Equal(true, BookSeam.Get(document, "IsDraft"));
    }

    // T2
    [Fact]
    public void Build_AnyStory_KindsAndImagesMatchThePlan()
    {
        const string id = "age11-14/long-walk";
        var story = Story("age11-14", 15, 150);
        var plan = Plan(story);
        Assert.Contains(plan.Pages, p => p.Kind == BookPageKind.Picture);
        Assert.Contains(plan.Pages, p => p.Kind == BookPageKind.Text && p.HasPicture);
        Assert.Contains(plan.Pages, p => p.Kind == BookPageKind.Text && !p.HasPicture);

        var document = BookSeam.Document(BookSeam.Build(story, id));
        var sheets = BookSeam.Sheets(document);

        Assert.Equal(plan.Pages.Select(p => p.Kind), sheets.Select(s => s.Kind));
        Assert.Equal(plan.Pages.Select(p => p.HasPicture), sheets.Select(s => s.Image is not null));
        var coverType = BookSeam.Type("CoverArt");
        var cover = BookSeam.CallStatic("CoverArt", "For", id)!;
        Assert.Equal(cover, BookSeam.Get(document, "Cover"));
        foreach (var (page, sheet) in plan.Pages.Zip(sheets))
        {
            if (page.Kind == BookPageKind.Text)
            {
                Assert.Equal(page.Text.Split("\n\n"), sheet.Paragraphs);
            }
            else if (page.Kind == BookPageKind.Picture)
            {
                Assert.Empty(sheet.Paragraphs);
            }

            if (sheet.Image is not null)
            {
                Assert.Equal("Drawing", sheet.Image.GetType().Name);
                var art = Assert.Single(sheet.Image.GetType().GetProperties(), p => p.PropertyType == coverType);
                Assert.Equal(BookSeam.Call(coverType, cover, "ForPage", sheet.Number), art.GetValue(sheet.Image));
            }
        }
    }

    // T3: the plan is made from the tokens, so a long name moves no text to another page.
    [Fact]
    public void Build_TwoDifferentNames_ProducesIdenticalPageBreaks()
    {
        var story = NameHeavyTemplate();
        var plan = Plan(story);
        Assert.Equal(32, plan.Pages.Count);

        foreach (var value in new[] { "Bo", "Mary Jane Ann Lou" })
        {
            var document = BookSeam.Document(
                BookSeam.Build(story, child: (Name(value), ChildWording.Girl)));
            var sheets = BookSeam.Sheets(document);

            Assert.Equal(plan.Pages.Select(p => p.Kind), sheets.Select(s => s.Kind));
            var expected = plan.Pages.Where(p => p.Kind == BookPageKind.Text)
                .Select(p => p.Text.Replace("{name}", value));
            var actual = sheets.Where(s => s.Kind == BookPageKind.Text)
                .Select(s => string.Join("\n\n", s.Paragraphs));
            Assert.Equal(expected, actual);
        }
    }

    // T4
    [Fact]
    public void Build_TemplateWithName_LeavesNoTokenOnAnyPage()
    {
        var document = BookSeam.Document(
            BookSeam.Build(ShortTemplate(), child: (Name("Mia"), ChildWording.Girl)));

        var strings = BookSeam.Strings(document);
        Assert.All(strings, s => Assert.True(s.IndexOfAny(['{', '}', '|']) < 0, $"Token left in: {s}"));
        var text = string.Join(' ', BookSeam.Sheets(document).SelectMany(s => s.Paragraphs));
        Assert.Contains("Mia found a lantern in the snow.", text);
        Assert.Contains("She is very brave.", text);
        Assert.Contains("carry her lamp", text);
        Assert.Equal("Mia and the Little Lantern", BookSeam.Get(document, "Title"));
    }

    // T5
    [Fact]
    public void Build_TemplateWithoutName_UsesSampleNameAndNeutralWording()
    {
        var document = BookSeam.Document(BookSeam.Build(ShortTemplate()));

        var strings = BookSeam.Strings(document);
        Assert.All(strings, s => Assert.True(s.IndexOfAny(['{', '}', '|']) < 0, $"Token left in: {s}"));
        var text = string.Join(' ', BookSeam.Sheets(document).SelectMany(s => s.Paragraphs));
        Assert.Contains("Kim found a lantern in the snow.", text);
        Assert.Contains("They are very brave.", text);
        Assert.Contains("carry their lamp", text);
        Assert.Equal("Kim and the Little Lantern", BookSeam.Get(document, "Title"));
    }

    // T6
    [Fact]
    public void Build_StoryWithArtLines_ExposesNoArtNoteText()
    {
        var plain = Story("preschool", 16, 30);
        var story = plain with
        {
            Body = "[art: SECRETFIRST lantern]\n\n" + plain.Body.Replace(
                "\n\nw5x1 ", "\n\n[art: SECRETMIDDLE door]\n\nw5x1 ") + "\n\n[art: SECRETLAST owl]"
        };
        Assert.Contains(Plan(story).Pages, p => p.ArtNote.Contains("SECRET"));

        var document = BookSeam.Document(BookSeam.Build(story));

        var strings = BookSeam.Strings(document);
        Assert.Contains(strings, s => s.Contains("w5x1 "));
        Assert.All(strings, s =>
        {
            Assert.DoesNotContain("SECRET", s);
            Assert.DoesNotContain("[art", s);
        });
    }

    // T7: a German site shows the English original, so English page limits apply.
    [Fact]
    public void Build_FallbackTranslation_PlansInTheLanguageOfTheShownText()
    {
        var shown = Story("class1-4", 29, 90);
        var asGerman = shown with { Language = "de" };
        // Precondition: the same text would make a different book with German limits.
        Assert.Equal(32, BookSizes.Automatic(Paragraphs(shown), "class1-4", "en"));
        Assert.Equal(64, BookSizes.Automatic(Paragraphs(asGerman), "class1-4", "de"));

        var english = BookSeam.Document(
            BookSeam.Build(shown, translation: StoryTranslation.Fallback));
        var german = BookSeam.Document(BookSeam.Build(asGerman));

        Assert.Equal("en", BookSeam.Get(english, "Language"));
        Assert.Equal(32, BookSeam.Sheets(english).Count);
        Assert.Equal("de", BookSeam.Get(german, "Language"));
        Assert.Equal(64, BookSeam.Sheets(german).Count);
    }

    // T8
    [Theory]
    [InlineData(70, 90, "TooLong")]
    [InlineData(1, 10, "TooShort")]
    public void Build_NoFittingSize_ReturnsReasonAndNoPages(int paragraphs, int words, string reason)
    {
        var story = Story("class1-4", paragraphs, words);
        Assert.Null(BookSizes.Automatic(Paragraphs(story), "class1-4", "en"));

        var result = BookSeam.Build(story);

        Assert.Null(BookSeam.Get(result, "Document"));
        Assert.Equal(reason, BookSeam.Get(result, "Failure")?.ToString());
    }
}

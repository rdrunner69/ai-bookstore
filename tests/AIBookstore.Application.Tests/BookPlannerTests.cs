using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>#53, design section 7 (S3 T11 to T15): the rules of the page planner.</summary>
public class BookPlannerTests
{
    private static int EnglishLimit(string age) => age switch
    {
        "preschool" => 40,
        "class1-4" => 90,
        "age11-14" => 200,
        _ => 300
    };

    // German pages hold 15% fewer words.
    private static int GermanLimit(string age) => EnglishLimit(age) * 85 / 100;

    // Numbered words, so a lost, repeated or moved word is visible. A full stop every ten words.
    private static string[] Story(int paragraphs, int wordsEach) =>
        Enumerable.Range(1, paragraphs)
            .Select(p => string.Join(' ', Enumerable.Range(1, wordsEach)
                .Select(w => $"p{p}w{w}" + (w % 10 == 0 || w == wordsEach ? "." : ""))))
            .ToArray();

    private static string[] Words(IEnumerable<string> texts) =>
        texts.SelectMany(t => t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();

    private static BookPage[] TextPages(BookPlan plan) =>
        plan.Pages.Where(p => p.Kind == BookPageKind.Text).ToArray();

    private static void AssertBook(BookPlan plan, string[] story, int size, int limit)
    {
        Assert.Null(plan.Rejection);
        Assert.Equal(size, plan.Pages.Count);
        Assert.Equal(BookPageKind.Title, plan.Pages[0].Kind);
        Assert.Equal(BookPageKind.Dedication, plan.Pages[1].Kind);
        Assert.Equal(BookPageKind.Text, plan.Pages[2].Kind);
        Assert.Equal(BookPageKind.End, plan.Pages[^1].Kind);
        Assert.All(plan.Pages.Skip(2).Take(size - 3),
            p => Assert.True(p.Kind is BookPageKind.Text or BookPageKind.Picture, $"{p.Kind} inside the story."));

        // No blank page: a text page has words, every other page has a picture to draw.
        Assert.All(plan.Pages, p =>
        {
            if (p.Kind == BookPageKind.Text) Assert.False(string.IsNullOrWhiteSpace(p.Text));
            else Assert.Equal(string.Empty, p.Text);
            Assert.False(string.IsNullOrWhiteSpace(p.ArtNote));
        });

        // No lost, repeated or moved word.
        Assert.Equal(Words(story), Words(TextPages(plan).Select(p => p.Text)));
        Assert.All(TextPages(plan), p => Assert.InRange(Words([p.Text]).Length, 1, limit));
    }

    // S3 T11, T15: every offered age, language and size gives exactly that book.
    [Theory]
    [InlineData("preschool", "en", 32)]
    [InlineData("preschool", "de", 32)]
    [InlineData("class1-4", "en", 32)]
    [InlineData("class1-4", "en", 64)]
    [InlineData("class1-4", "de", 32)]
    [InlineData("class1-4", "de", 64)]
    [InlineData("age11-14", "en", 32)]
    [InlineData("age11-14", "de", 32)]
    [InlineData("age11-14", "de", 64)]
    [InlineData("age15-18", "en", 64)]
    [InlineData("age15-18", "de", 32)]
    public void Plan_StoryFillingEverySlot_GivesExactBookWithAllText(string age, string language, int size)
    {
        var story = Story(size - 3, GermanLimit(age));

        var plan = BookPlanner.Plan(story, age, language, size);

        AssertBook(plan, story, size, language == "de" ? GermanLimit(age) : EnglishLimit(age));
        Assert.DoesNotContain(plan.Pages, p => p.Kind == BookPageKind.Picture);
    }

    // S3 T12: art fills at most a third of the free pages and is spread between the text.
    [Theory]
    [InlineData(32, 20)]
    [InlineData(64, 41)]
    public void Plan_TwoThirdsOfSlots_FillsTheRestWithSpreadArt(int size, int textPages)
    {
        var story = Story(textPages, GermanLimit("class1-4"));

        var plan = BookPlanner.Plan(story, "class1-4", "en", size);

        AssertBook(plan, story, size, EnglishLimit("class1-4"));
        var pictures = plan.Pages.Count(p => p.Kind == BookPageKind.Picture);
        Assert.Equal(size - 3 - textPages, pictures);
        Assert.InRange(pictures, 1, (size - 3) / 3);
        Assert.DoesNotContain(plan.Pages.Zip(plan.Pages.Skip(1)),
            pair => pair.First.Kind == BookPageKind.Picture && pair.Second.Kind == BookPageKind.Picture);
    }

    // T3: there is no 16 page book, so the planner does not lay one out.
    [Theory]
    [InlineData("preschool", "de")]
    [InlineData("class1-4", "en")]
    [InlineData("age11-14", "de")]
    [InlineData("age15-18", "en")]
    public void Plan_16Pages_Throws(string age, string language)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BookPlanner.Plan(Story(13, 10), age, language, 16));
    }

    // T4: a story too short for 32 pages is refused, never laid out in a smaller book.
    [Theory]
    [InlineData("preschool", "de")]
    [InlineData("class1-4", "en")]
    [InlineData("age11-14", "de")]
    [InlineData("age15-18", "en")]
    public void Plan_ShortStoryAt32_RejectsTooShort(string age, string language)
    {
        var plan = BookPlanner.Plan(Story(13, 10), age, language, 32);

        Assert.Equal(BookRejection.TooShort, plan.Rejection);
        Assert.Empty(plan.Pages);
    }

    // S3 T14: the German limit is lower. Two 18 word paragraphs share an English page only.
    [Fact]
    public void Plan_Preschool_GermanPageHoldsFewerWordsThanEnglish()
    {
        var english = BookPlanner.Plan(Story(40, 18), "preschool", "en", 32);
        var german = BookPlanner.Plan(Story(20, 18), "preschool", "de", 32);

        AssertBook(english, Story(40, 18), 32, 40);
        Assert.Equal(20, TextPages(english).Length);
        Assert.All(TextPages(english), p => Assert.Equal(36, Words([p.Text]).Length));
        AssertBook(german, Story(20, 18), 32, 34);
        Assert.All(TextPages(german), p => Assert.Equal(18, Words([p.Text]).Length));
        Assert.Equal(BookRejection.TooLong, BookPlanner.Plan(Story(40, 18), "preschool", "de", 32).Rejection);
    }
    // S3 T14: one long paragraph is divided, and no page is over the limit.
    [Theory]
    [InlineData("preschool", "de", 34)]
    [InlineData("class1-4", "de", 76)]
    [InlineData("age11-14", "de", 170)]
    [InlineData("age15-18", "de", 255)]
    [InlineData("age15-18", "en", 300)]
    public void Plan_OneLongParagraph_KeepsEveryPageWithinTheLimit(string age, string language, int limit)
    {
        // Sentences of ten words do not pack a page to the limit, so twelve limits fit 29 pages and half fill them.
        var story = Story(1, limit * 12);

        var plan = BookPlanner.Plan(story, age, language, 32);

        AssertBook(plan, story, 32, limit);
    }

    // S3 T13: one page more than the book holds is refused, never cut.
    [Theory]
    [InlineData("preschool", 32)]
    [InlineData("class1-4", 32)]
    [InlineData("class1-4", 64)]
    [InlineData("age15-18", 64)]
    public void Plan_OneTextPageTooMany_RejectsTooLongWithoutPages(string age, int size)
    {
        var story = Story(size - 2, GermanLimit(age));

        var plan = BookPlanner.Plan(story, age, "de", size);

        Assert.Equal(BookRejection.TooLong, plan.Rejection);
        Assert.Empty(plan.Pages);
    }

    // S3 T15: preschool has no 64 page book, whatever the length.
    [Theory]
    [InlineData(20, BookRejection.TooShort)]
    [InlineData(40, BookRejection.TooLong)]
    public void Plan_Preschool64_IsRejected(int paragraphs, BookRejection reason)
    {
        var plan = BookPlanner.Plan(Story(paragraphs, 34), "preschool", "en", 64);

        Assert.Equal(reason, plan.Rejection);
        Assert.Empty(plan.Pages);
    }

    // S3 T12: too short gives a reason instead of blank or repeated pages.
    [Theory]
    [InlineData(1, 39, 32)]
    [InlineData(13, 10, 32)]
    [InlineData(13, 10, 64)]
    public void Plan_TooLittleText_RejectsTooShortWithoutPages(int paragraphs, int wordsEach, int size)
    {
        var plan = BookPlanner.Plan(Story(paragraphs, wordsEach), "class1-4", "de", size);

        Assert.Equal(BookRejection.TooShort, plan.Rejection);
        Assert.Empty(plan.Pages);
    }

    // S3 T13: art lines and page breaks are instructions, never printed, and the text around them stays.
    [Fact]
    public void Plan_ArtLinesAndPageBreaks_AreNotPrintedAndLoseNoText()
    {
        var text = Story(20, 60);
        var story = text.SelectMany(p => new[] { "[art: A red kite.]", p, "[page]" }).ToArray();

        var plan = BookPlanner.Plan(story, "class1-4", "en", 32);

        AssertBook(plan, text, 32, 90);
        Assert.Equal(20, TextPages(plan).Length);
        Assert.All(TextPages(plan), p => Assert.Equal("A red kite.", p.ArtNote));
    }

    // S3 T13, T14: dividing a page never tears a name or choice token apart.
    [Fact]
    public void Plan_ShortTemplate_KeepsTokensWhole()
    {
        var story = Enumerable.Repeat("{name} saw {a red kite|an old boat} near the pond today.", 40).ToArray();

        var plan = BookPlanner.Plan(story, "preschool", "de", 32);

        Assert.Null(plan.Rejection);
        var text = TextPages(plan);
        Assert.Equal(40, text.Sum(p => p.Text.Split("{a red kite|an old boat}").Length - 1));
        Assert.Equal(40, text.Sum(p => p.Text.Split("{name}").Length - 1));
        Assert.Equal(Words(story), Words(text.Select(p => p.Text)));
    }

    [Theory]
    [InlineData("en", 24)]
    [InlineData("de", 0)]
    public void Plan_OtherPageCount_Throws(string language, int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => BookPlanner.Plan(Story(9, 30), "class1-4", language, size));
    }

    [Fact]
    public void Plan_UnknownLanguage_Throws()
    {
        Assert.Throws<ArgumentException>(() => BookPlanner.Plan(Story(9, 30), "class1-4", "fr", 32));
    }
}

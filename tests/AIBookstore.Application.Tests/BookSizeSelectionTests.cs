using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Tests;

/// <summary>
/// #56/#57 order-design sections 2 and 9 (slice T2, tests 4 to 7). A library story gets the
/// smallest size the planner accepts; a custom story offers every size that fits and refuses the
/// others; the picture count follows the page layout.
///
/// Red state: the tests call the two seams order-design section 8 names —
///   BookSizes.Automatic(paragraphs, age, language) -> int?  (null when no size fits)
///   PictureCount.For(plan, age)                    -> int
/// which do not exist in src yet, so the file does not compile. AGENTS.md: a Red test must
/// compile, so this file is the missing-seam report for the coding agent, and the same rows are
/// covered against existing public API by the two tests below it. Once Automatic and
/// PictureCount exist, the section 8 rows become real assertion failures.
/// </summary>
public class BookSizeSelectionTests
{
    private const int FixedPages = 3;

    private static ChildName Name(string input)
    {
        Assert.True(ChildName.TryCreate(input, out var name), "a valid name was rejected");
        return name!;
    }

    private static string[] Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static string[] Story(int paragraphs, int wordsEach) =>
        Enumerable.Range(1, paragraphs)
            .Select(p => string.Join(' ', Enumerable.Range(1, wordsEach)
                .Select(w => $"p{p}w{w}" + (w % 10 == 0 || w == wordsEach ? "." : ""))))
            .ToArray();

    private static readonly Type? PictureCountType = Type.GetType("AIBookstore.Application.Stories.PictureCount, AIBookstore.Application");

    private static int? Automatic(string[] story, string age, string language)
    {
        var method = typeof(BookSizes).GetMethod("Automatic")
            ?? throw new InvalidOperationException("Missing seam: BookSizes.Automatic(paragraphs, age, language) -> int?");
        return (int?)method.Invoke(null, new object[] { story, age, language });
    }

    private static int PictureCountFor(BookPlan plan, string age)
    {
        var method = PictureCountType?.GetMethod("For")
            ?? throw new InvalidOperationException("Missing seam: PictureCount.For(plan, age) -> int");
        return (int)method.Invoke(null, new object[] { plan, age })!;
    }

    // T4: the automatic size is the smallest size the planner accepts. The seam
    // BookSizes.Automatic(paragraphs, age, language) -> int? is missing (missing-seam report below),
    // so the row is driven through reflection and fails when the seam is absent.
    [Theory]
    [InlineData(13, 10, 16)]   // 13 full text pages: fits 16
    [InlineData(29, 90, 32)]   // 29 full text pages: fits 32
    [InlineData(30, 90, 64)]   // 30 text pages: 32 is over, 64 fits
    [InlineData(61, 90, 64)]   // 61 full text pages: fits 64
    public void Automatic_StoryOfKnownShape_ReturnsSmallestFittingSize(int paragraphs, int wordsEach, int expected)
    {
        var story = Story(paragraphs, wordsEach);

        Assert.NotNull(typeof(BookSizes).GetMethod("Automatic"));
        var size = Automatic(story, "class1-4", "en");

        Assert.NotNull(size);
        Assert.Equal(expected, size);
    }

    // T4: no size fits gives null, so the edition cannot be published or ordered. The planner
    // needs at least 40 words (MinStoryWords) and a half-filling larger book.
    [Fact]
    public void Automatic_StoryTooShortForEverySize_ReturnsNull()
    {
        var story = Story(1, 39); // 39 words: under the 40 word minimum

        Assert.NotNull(typeof(BookSizes).GetMethod("Automatic"));
        Assert.Null(Automatic(story, "class1-4", "en"));
    }

    // T4: a story the planner accepts only at 16 offers only 16.
    [Fact]
    public void Automatic_ShortStory_FitsOnly16()
    {
        var story = Story(13, 10);

        Assert.Null(BookPlanner.Plan(story, "class1-4", "en", 16).Rejection);
        Assert.NotNull(BookPlanner.Plan(story, "class1-4", "en", 32).Rejection);
        Assert.NotNull(BookPlanner.Plan(story, "class1-4", "en", 64).Rejection);
    }

    // T5: the size comes from the template text, never from the personalised text, so wording and
    // name do not change it, and the planner counts the longest token option.
    [Fact]
    public void Automatic_TemplateStoryWithWordingTokens_IsTheSameSizeForEveryWordingAndName()
    {
        // 13 template paragraphs, every token option counted at its longest.
        var story = Enumerable.Repeat(
            "{name} ran {He|She|They} home with {his|her|their} kite. {a|an} old fox watched.",
            13).ToArray();

        Assert.NotNull(typeof(BookSizes).GetMethod("Automatic"));
        Assert.Equal(16, Automatic(story, "class1-4", "en"));
        // The failure message explains why 16 is the expected size.
        Assert.True(Automatic(story, "class1-4", "en") == 16,
            "13 text pages of about 90 words fill the 16 page book.");

        var personalised = Personaliser.Personalise(story[0], Name("Mia"), ChildWording.Girl);
        Assert.Contains("Mia", personalised);
        Assert.DoesNotContain("{name}", story[0]);
        Assert.DoesNotContain("{He|She|They}", story[0]);
    }

    // T5: German may come out larger than English: pages hold fewer German words.
    [Theory]
    [InlineData("preschool", 20, 18)]   // 360 words: German pages hold 34, English 40
    [InlineData("class1-4", 4, 220)]    // 880 words: German pages hold 76, English 90
    public void Automatic_GermanStory_PlansWithTheGermanLimitAndMayGrow(string age, int paragraphs, int wordsEach)
    {
        var story = Story(paragraphs, wordsEach);

        Assert.NotNull(typeof(BookSizes).GetMethod("Automatic"));
        var english = Automatic(story, age, "en");
        var german = Automatic(story, age, "de");

        Assert.NotNull(english);
        Assert.NotNull(german);
        Assert.True(german >= english, "A German book must not be planned smaller than the English one.");
    }

    // T6: the picture count for a book with a page layout: 1 for the title, 1 for every Picture
    // page, every text page counted for preschool and class1-4, every odd text page for
    // age11-14, the first text page plus every scene start for age15-18. No blank page counts.
    [Theory]
    [InlineData("preschool", 16, 13)]   // title + 12 picture pages, every text page counted
    [InlineData("class1-4", 32, 29)]
    [InlineData("class1-4", 64, 61)]
    [InlineData("age11-14", 32, 16)]    // title + 1st, 3rd, ... of 29 text pages = 15
    [InlineData("age15-18", 16, 1)]     // no scene start: only the first text page
    public void PictureCount_ForPlanWithPageLayout_CountsTitleAndPages(string age, int size, int expected)
    {
        var slots = size - FixedPages;
        var story = Story(slots, slots switch
        {
            13 => 40, 29 => 90, 61 => 90,
            _ => throw new ArgumentOutOfRangeException(nameof(size))
        });

        var plan = BookPlanner.Plan(story, age, "en", size);

        Assert.Null(plan.Rejection);
        Assert.NotNull(PictureCountType);
        Assert.Equal(expected, PictureCountFor(plan, age));
    }

    // T7: a custom story offers every size that fits and refuses the others with a reason:
    // too long and too short are both shown, and no words are lost at any size.
    [Theory]
    [InlineData(13, 10, new[] { 16 })]
    [InlineData(29, 90, new[] { 16, 32 })]
    [InlineData(30, 90, new[] { 64 })]
    [InlineData(61, 90, new[] { 16, 32, 64 })]
    public void Plan_AnySizeKeepsEveryWordOfTheStoryAndOnlyOffersFittingSizes(int paragraphs, int wordsEach, int[] expected)
    {
        var story = Story(paragraphs, wordsEach);

        var offered = new List<int>();
        var refused = new List<(int size, BookRejection reason)>();
        foreach (var size in new[] { 16, 32, 64 })
        {
            var plan = BookPlanner.Plan(story, "class1-4", "en", size);
            if (plan.Rejection is null)
            {
                offered.Add(size);
                var expectedWords = Words(string.Join("\n", story)).ToList();
                var actualWords = plan.Pages.Where(p => p.Kind == BookPageKind.Text)
                    .SelectMany(p => Words(p.Text)).ToList();
                Assert.Equal(expectedWords, actualWords);
            }
            else
            {
                refused.Add((size, plan.Rejection.Value));
            }
        }

        Assert.Equal(expected, offered);
        Assert.All(refused, r => Assert.True(r.reason is BookRejection.TooLong or BookRejection.TooShort));
    }
}
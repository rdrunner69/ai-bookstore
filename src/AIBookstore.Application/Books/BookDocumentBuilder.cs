using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Books;

/// <param name="Story">The story as shown, in the language shown, with its tokens.</param>
/// <param name="Child">Null shows a template with the sample name.</param>
public sealed record BookSource(
    ParsedStory Story,
    string StoryId,
    bool IsDraft,
    (ChildName Name, ChildWording Wording)? Child,
    string DedicationKey,
    StoryTranslation Translation);

/// <summary>Why there is no book.</summary>
public enum BookFailure
{
    TooLong,
    TooShort,
    InvalidStory,
    NameRequired
}

/// <summary>Either a document, or the reason there is none.</summary>
public sealed record BookDocumentResult(BookDocument? Document, BookFailure? Failure);

public interface IBookDocumentBuilder
{
    BookDocumentResult Build(BookSource source);
}

/// <summary>
/// Turns a story into the pages of a book. The plan is made from the text with its tokens and
/// personalised page by page afterwards, so every child gets the same page breaks.
/// Art notes are never copied into the document.
/// </summary>
public sealed class BookDocumentBuilder : IBookDocumentBuilder
{
    /// <summary>Stands in for the child: reads well in a story of any language.</summary>
    public const string SampleName = "Kim";

    private readonly IBookTextSource? _texts;

    /// <summary>A book without printed sentences: the dedication and end pages stay empty.</summary>
    public BookDocumentBuilder()
    {
    }

    public BookDocumentBuilder(IBookTextSource texts) => _texts = texts;

    public BookDocumentResult Build(BookSource source)
    {
        try
        {
            return Lay(source);
        }
        catch (Exception e) when (e is StoryFormatException or ArgumentException)
        {
            // Bad tokens, or an age group or language the planner does not know.
            return Fail(BookFailure.InvalidStory);
        }
    }

    private BookDocumentResult Lay(BookSource source)
    {
        var story = source.Story;
        var paragraphs = StoryCleaner.Clean(story.Body, story.Title).Paragraphs;
        var size = BookSizes.Automatic(paragraphs, story.AgeGroup, story.Language);
        var plan = BookPlanner.Plan(paragraphs, story.AgeGroup, story.Language, size ?? 32, story.Untranslated);
        var preview = plan.Rejection is null
            ? null
            : ScreenPreview.For(paragraphs, story.AgeGroup, story.Language, story.Untranslated);
        if (preview is null && plan.Rejection is { } rejection)
        {
            return Fail(rejection == BookRejection.TooLong ? BookFailure.TooLong : BookFailure.TooShort);
        }

        var show = Personalisation(source);
        var cover = CoverArt.For(source.StoryId);
        var texts = _texts?.For(story.Language, source.DedicationKey, source.Translation,
            story.Source, story.IsPublicDomain);
        var sheets = (preview ?? plan).Pages
            .Select((page, index) => new BookSheet(
                index + 1,
                page.Kind,
                Paragraphs(page, show, texts),
                page.HasPicture ? new BookImage.Drawing(cover.ForPage(index + 1)) : null)
            {
                Original = page.OriginalBlocks
            })
            .ToList();

        return new BookDocumentResult(
            new BookDocument(
                show(story.Title), story.Language, story.AgeGroup, source.IsDraft, cover, sheets)
            {
                Untranslated = story.Untranslated,
                ScreenOnly = preview is not null
            },
            null);
    }

    // The planner leaves the dedication and end pages empty; their sentences are printed, not personalised.
    private static IReadOnlyList<string> Paragraphs(BookPage page, Func<string, string> show, BookTexts? texts) =>
        page.Kind switch
        {
            BookPageKind.Dedication => texts?.Dedication is { } dedication ? [dedication] : [],
            BookPageKind.End => texts?.Imprint ?? [],
            _ => show(page.Text).Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
        };

    // Classics are shown as written; a template never shows its tokens.
    private static Func<string, string> Personalisation(BookSource source)
    {
        if (!source.Story.IsTemplate)
        {
            return text => text;
        }

        var (name, wording) = source.Child ?? (Sample(), ChildWording.Neutral);
        return text => Personaliser.Personalise(text, name, wording);
    }

    private static ChildName Sample() =>
        ChildName.TryCreate(SampleName, out var name)
            ? name
            : throw new InvalidOperationException("The sample name is not a valid name.");

    private static BookDocumentResult Fail(BookFailure failure) => new(null, failure);
}

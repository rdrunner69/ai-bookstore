namespace AIBookstore.Application.Books;

public enum BookPageKind
{
    Title,
    Dedication,
    Text,
    Picture,
    End
}

/// <summary>Why a story cannot be made into a book of the asked size.</summary>
public enum BookRejection
{
    TooLong,
    TooShort
}

/// <param name="Text">Empty on picture, title, dedication and end pages; the renderer fills the last three.</param>
public sealed record BookPage(BookPageKind Kind, string Text, string ArtNote)
{
    /// <summary>The text on the page follows a page break or holds a chapter heading.</summary>
    public bool StartsScene { get; init; }

    /// <summary>The page needs a story illustration.</summary>
    public bool HasPicture { get; init; }

    /// <summary>The paragraphs (from 0) of the page left in the original language.</summary>
    public IReadOnlyList<int> OriginalBlocks { get; init; } = [];
}

/// <summary>Either all interior pages of a book, or no page and the reason.</summary>
public sealed record BookPlan(IReadOnlyList<BookPage> Pages, BookRejection? Rejection);

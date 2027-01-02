namespace AIBookstore.Application.Books;

/// <summary>The side of an open book a page is on.</summary>
public enum BookSide
{
    Left,
    Right
}

/// <summary>What is shown in the picture space of a page.</summary>
public abstract record BookImage
{
    private BookImage()
    {
    }

    /// <summary>The drawn art of the story.</summary>
    public sealed record Drawing(CoverArt Art) : BookImage;

    /// <summary>An uploaded picture. Personal data: it never prints its bytes.</summary>
    public sealed record Photo(ReadOnlyMemory<byte> Bytes, string ContentType, int Width, int Height) : BookImage
    {
        public override string ToString() => nameof(Photo);
    }
}

/// <summary>One interior page, ready to show.</summary>
public sealed record BookSheet(int Number, BookPageKind Kind, IReadOnlyList<string> Paragraphs, BookImage? Image)
{
    /// <summary>Odd pages are on the right, even pages on the left.</summary>
    public BookSide Side => Number % 2 == 0 ? BookSide.Left : BookSide.Right;
}

/// <summary>The interior of a book, the same for every output.</summary>
public sealed record BookDocument(
    string Title,
    string Language,
    string AgeGroup,
    bool IsDraft,
    CoverArt Cover,
    IReadOnlyList<BookSheet> Pages);

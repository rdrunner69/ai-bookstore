using AIBookstore.Application.Stories;

namespace AIBookstore.Application.Books;

/// <summary>The sentences printed in a book, in the language of the book.</summary>
/// <param name="Dedication">Null when no dedication was chosen.</param>
/// <param name="Imprint">The imprint, one entry per line.</param>
public sealed record BookTexts(string? Dedication, IReadOnlyList<string> Imprint);

public interface IBookTextSource
{
    /// <param name="language">The language of the book, not of the user interface.</param>
    /// <param name="dedicationKey">One of <see cref="BookOptions.Dedications"/>, or empty for none.</param>
    /// <param name="translation">How the shown story relates to the book language.</param>
    /// <exception cref="ArgumentException">The dedication key is unknown.</exception>
    BookTexts For(string language, string dedicationKey, StoryTranslation translation);

    /// <inheritdoc cref="For(string, string, StoryTranslation)"/>
    /// <param name="source">The credit the story names, empty if it names none.</param>
    /// <param name="isPublicDomain">Without a credit, such a story is not the shop's own.</param>
    BookTexts For(string language, string dedicationKey, StoryTranslation translation,
        string source, bool isPublicDomain);
}

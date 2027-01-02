using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

/// <summary>A story as a book: /stories/{id}/book and POST /personalise/book.</summary>
/// <param name="Document">Null when the story does not fit any book size.</param>
public sealed record BookViewModel(string Id, string Title, bool IsDraft, BookDocument? Document)
{
    public StoryTranslation Translation { get; init; }

    public IReadOnlyList<int> Untranslated { get; init; } = [];
}
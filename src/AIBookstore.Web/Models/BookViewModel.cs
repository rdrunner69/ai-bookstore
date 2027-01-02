using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

/// <summary>A library story as a book, at /stories/{id}/book.</summary>
/// <param name="Document">Null when the story does not fit any book size.</param>
public sealed record BookViewModel(string Id, string Title, bool IsDraft, BookDocument? Document)
{
    public StoryTranslation Translation { get; init; }
}
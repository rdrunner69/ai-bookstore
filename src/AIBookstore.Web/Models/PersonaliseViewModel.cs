using System.Text.RegularExpressions;
using AIBookstore.Application.Stories;

namespace AIBookstore.Web.Models;

public sealed record StoryChoice(string Id, string Label, bool IsDraft);

// Holds personalised text only for the one response. The name is kept for one use: the hidden
// field of the POST form that asks for the book.
public sealed record BookPreview(
    string Title, bool IsDraft, string AgeGroup, IReadOnlyList<StoryPage> Pages, ChildName Child)
{
    public StoryTranslation Translation { get; init; }

    /// <summary>What of the shown translation is still in English; 0 is the title.</summary>
    public IReadOnlyList<int> Untranslated { get; init; } = [];
}

public sealed record PersonaliseViewModel(IReadOnlyList<StoryChoice> Stories)
{
    public string? StoryId { get; init; }

    public ChildWording Wording { get; init; } = ChildWording.Neutral;

    public bool NameError { get; init; }

    public bool StoryNotFound { get; init; }

    public BookPreview? Preview { get; init; }

    // A title for the story list, before any name is known.
    public static string LabelFor(string title, string childPlaceholder)
    {
        var label = Regex.Replace(title, @"\{[^{}|]*\|[^{}|]*\|([^{}|]*)\}", "$1")
            .Replace("{name}", childPlaceholder, StringComparison.Ordinal);
        return label.Length == 0 ? label : char.ToUpperInvariant(label[0]) + label[1..];
    }
}

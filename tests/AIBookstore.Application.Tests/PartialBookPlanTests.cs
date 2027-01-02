using AIBookstore.Application.Books;
using AIBookstore.Application.Stories;
using Xunit;

namespace AIBookstore.Application.Tests;

/// <summary>#61 review: marks follow the text through the book layout without changing it.</summary>
public class PartialBookPlanTests
{
    private static string Words(string word) =>
        string.Join(' ', Enumerable.Repeat(string.Join(' ', Enumerable.Repeat(word, 11)) + ".", 3));

    // Twelve paragraphs are too few for a preschool book, so pages are divided, also inside a paragraph.
    [Fact]
    public void Plan_DividedPages_KeepTheMarksOnTheirTextAndTheSameLayout()
    {
        string[] paragraphs =
        [
            Words("Wort"), Words("word"), Words("Wort"), Words("word"), Words("Wort"), Words("Wort"),
            Words("Wort"), Words("Wort"), Words("Wort"), Words("Wort"), Words("Wort"), Words("Wort")
        ];

        var plain = BookPlanner.Plan(paragraphs, "preschool", "de", 32);
        var marked = BookPlanner.Plan(paragraphs, "preschool", "de", 32, new HashSet<int> { 2, 4 });

        Assert.Null(marked.Rejection);
        Assert.Equal(plain.Pages.Select(p => p.Text), marked.Pages.Select(p => p.Text));
        var blocks = marked.Pages
            .Where(p => p.Kind == BookPageKind.Text)
            .SelectMany(p => p.Text.Split("\n\n").Select((text, i) => (text, English: p.OriginalBlocks.Contains(i))))
            .ToList();
        Assert.True(blocks.Count > paragraphs.Length);
        Assert.All(blocks, b => Assert.Equal(b.text.Contains("word"), b.English));
    }
}

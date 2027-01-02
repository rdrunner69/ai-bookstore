using System.Text;
using System.Text.RegularExpressions;

namespace AIBookstore.Application.Stories;

public static class PageSplitter
{
    private static readonly Regex OrdinalBeforeChapter = new(
        @"\G(?<=\b\d+)\.(?=\s+kapitel\b)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static IReadOnlyList<StoryPage> Split(
        IReadOnlyList<string> paragraphs, string ageGroup, IReadOnlyCollection<int>? original = null) =>
        Split(paragraphs, WordLimit(ageGroup), original);

    // original names, from 1, the paragraphs left in the original language.
    internal static IReadOnlyList<StoryPage> Split(
        IReadOnlyList<string> paragraphs, int limit, IReadOnlyCollection<int>? original = null)
    {
        var pages = new List<StoryPage>();
        var text = new StringBuilder();
        var art = new List<string>();
        var pendingArt = new List<string>();
        var words = 0;
        var pendingScene = false;
        var startsScene = false;

        // The page is built from blocks separated by blank lines; each belongs to one paragraph.
        var originalBlocks = new List<int>();
        var blocks = 0;
        var number = 0;

        void ClosePage()
        {
            if (text.Length == 0)
            {
                return;
            }

            var result = ArtNote.Extract(string.Join('\n', art.Append(text.ToString())));
            pages.Add(new StoryPage(pages.Count + 1, result.Text, result.ArtNote)
            {
                OriginalBlocks = originalBlocks.ToArray(),
                StartsScene = startsScene
            });
            originalBlocks.Clear();
            blocks = 0;
            text.Clear();
            art.Clear();
            words = 0;
            startsScene = false;
        }

        // A heading on its own leaves the scene start to the text that follows it.
        void Add(string unit, int count, string joiner, bool isHeading = false)
        {
            if (words + count > limit)
            {
                ClosePage();
            }

            if (text.Length == 0 || joiner == "\n\n")
            {
                if (original?.Contains(number) == true)
                {
                    originalBlocks.Add(blocks);
                }

                blocks++;
            }

            if (text.Length > 0)
            {
                text.Append(joiner);
            }

            text.Append(unit);
            words += count;
            if (!isHeading)
            {
                startsScene |= pendingScene;
                pendingScene = false;
            }

            art.AddRange(pendingArt);
            pendingArt.Clear();
        }

        foreach (var paragraph in paragraphs)
        {
            number++;
            if (StoryMarkers.IsArtLine(paragraph))
            {
                pendingArt.Add(paragraph);
            }
            else if (StoryMarkers.IsPageBreak(paragraph))
            {
                // Art written before the break belongs to the page it ends.
                if (text.Length > 0)
                {
                    art.AddRange(pendingArt);
                    pendingArt.Clear();
                }

                ClosePage();
                pendingScene = true;
            }
            else if (CountWords(paragraph) <= limit)
            {
                pendingScene |= StoryMarkers.IsChapterHeading(paragraph);
                Add(paragraph, CountWords(paragraph), "\n\n", StoryMarkers.IsHeadingOnly(paragraph));
            }
            else
            {
                pendingScene |= StoryMarkers.IsChapterHeading(paragraph);
                var joiner = "\n\n";
                foreach (var sentence in Sentences(paragraph))
                {
                    // A sentence longer than a whole page is continued word by word on the next one.
                    var count = CountWords(sentence);
                    IEnumerable<string> units = count > limit ? Words(sentence) : [sentence];
                    foreach (var unit in units)
                    {
                        Add(unit, CountWords(unit), joiner);
                        joiner = " ";
                    }
                }
            }
        }

        art.AddRange(pendingArt);
        ClosePage();

        // Art lines after the last text still have to pass the brace check.
        if (pages.Count == 0 && art.Count > 0)
        {
            ArtNote.Extract(string.Join('\n', art));
        }

        return pages;
    }

    // A {a|b|c} token is one unit even when its options contain spaces, and so is "2. Kapitel".
    private static IEnumerable<string> Words(string text) =>
        Regex.Matches(text, @"\b\d+\.\s+(?i:kapitel)\b[^\s{}]*|(?:\{[^{}]*\}|[^\s{}]|[{}])+").Select(m => m.Value);

    internal static int WordLimit(string ageGroup) => ageGroup switch
    {
        "preschool" => 40,
        "class1-4" => 90,
        "age11-14" => 200,
        "age15-18" => 300,
        _ => throw new ArgumentException("Unknown age group.", nameof(ageGroup))
    };

    // A {a|b|c} token counts as its longest option.
    internal static int CountWords(string text)
    {
        var longest = Regex.Replace(
            text,
            @"\{([^{}]*\|[^{}]*)\}",
            match => match.Groups[1].Value.Split('|').MaxBy(Tokens)!);

        return Tokens(longest);
    }

    private static int Tokens(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    internal static IEnumerable<string> Sentences(string paragraph)
    {
        var start = 0;
        foreach (Match end in StoryMarkers.SentenceEnd.Matches(paragraph))
        {
            // The dot of "2. Kapitel" is an ordinal, not the end of a sentence.
            if (OrdinalBeforeChapter.IsMatch(paragraph, end.Index))
            {
                continue;
            }

            yield return paragraph[start..(end.Index + end.Length)].Trim();
            start = end.Index + end.Length;
        }

        var rest = paragraph[start..].Trim();
        if (rest.Length > 0)
        {
            yield return rest;
        }
    }
}

using System.Globalization;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Stories;

namespace StoryTool;

/// <summary>What translate needs beyond the catalog.</summary>
public sealed record TranslationSetup(IAiClient Ai, StoryVariantWriter Writer);

/// <summary>
/// The command line of StoryTool. Exit codes: 0 done, 1 the command failed, 2 wrong usage or setup.
/// </summary>
public static class StoryToolApp
{
    private const int Ok = 0;
    private const int Failed = 1;
    private const int Usage = 2;

    // Library stories are English; variants in other languages come with #61.
    private const string Language = "en";
    private const string Languages = "original";

    // Stands in for the child, as on the shop's product page, so no token is ever printed.
    private const string SampleName = "Kim";

    private static readonly string[] AgeGroups = ["preschool", "class1-4", "age11-14", "age15-18"];

    private const string Help = """
        Usage: StoryTool <command>

          propose <storyKey> <protagonist>   Draft a name template for a story (needs Ollama).
          pages <storyKey> [--page n] [--age group]
                                             Print the story page by page, as split for the age
                                             group of the story, or for --age.
          list [--age group]                 List stories with page counts and languages.
                                             --age lists the stories of that age group only.
          check                              Report stories that fit no book size for their age
                                             label. Changes nothing.
          --help                             Show this text.

        A story key is the path in the library without .txt, for example preschool/story-1.
        Age groups: preschool, class1-4, age11-14, age15-18.
        Run from inside the repository. Overrides: StoryLibrary__Path, Ollama__BaseUrl, Ollama__Model.

        Exit codes: 0 done (also when check has findings), 1 the command failed
        (story not found or broken, no such page), 2 wrong usage or setup.
        """;

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<IStoryCatalog?> catalog,
        Func<string, string, Task<int>> propose,
        Func<TranslationSetup?>? translation = null)
    {
        switch (args)
        {
            case ["--help" or "-h" or "help"]:
                output.WriteLine(Help);
                return Ok;
            case ["propose", var storyKey, var protagonist]:
                return await propose(storyKey, protagonist);
            case ["pages", var storyKey, .. var rest] when !storyKey.StartsWith('-'):
                return ReadOptions(rest, ["--page", "--age"]) is { } pages
                    ? await WithCatalog(c => PagesAsync(c, storyKey, pages.Page, pages.Age, output, error))
                    : Wrong();
            case ["list", .. var rest]:
                return ReadOptions(rest, ["--age"]) is { } list
                    ? await WithCatalog(c => ListAsync(c, list.Age, output))
                    : Wrong();
            case ["check"]:
                return await WithCatalog(c => CheckAsync(c, output));
            default:
                return Wrong();
        }

        int Wrong()
        {
            error.WriteLine($"Wrong arguments: {(args.Length == 0 ? "no command" : string.Join(' ', args))}");
            error.WriteLine("Run StoryTool --help for the commands.");
            return Usage;
        }

        async Task<int> WithCatalog(Func<IStoryCatalog, Task<int>> command)
        {
            if (catalog() is { } found)
            {
                return await command(found);
            }

            error.WriteLine("Story library not found. Set StoryLibrary__Path or run inside the repository.");
            return Usage;
        }
    }

    // Each option at most once, each with a valid value; null if anything else is there.
    private static (int? Page, string? Age)? ReadOptions(string[] args, string[] allowed)
    {
        int? page = null;
        string? age = null;
        for (var i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !allowed.Contains(args[i]))
            {
                return null;
            }

            var value = args[i + 1];
            if (args[i] == "--age" && age is null && AgeGroups.Contains(value))
            {
                age = value;
            }
            else if (args[i] == "--page" && page is null
                && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number > 0)
            {
                page = number;
            }
            else
            {
                return null;
            }
        }

        return (page, age);
    }

    private static async Task<int> PagesAsync(
        IStoryCatalog catalog, string storyKey, int? page, string? age, TextWriter output, TextWriter error)
    {
        var text = await catalog.ReadAsync(storyKey);
        if (text is null)
        {
            error.WriteLine($"Story not found: {storyKey}");
            return Failed;
        }

        try
        {
            var story = StoryParser.Parse(text);
            var ageGroup = age ?? story.AgeGroup;
            var pages = PageSplitter.Split(StoryCleaner.Clean(story.Body, story.Title).Paragraphs, ageGroup);
            if (page > pages.Count)
            {
                error.WriteLine($"{storyKey} has {pages.Count} page(s) for {ageGroup}; there is no page {page}.");
                return Failed;
            }

            output.WriteLine($"{storyKey}: {Readable(story.IsTemplate, story.Title)} ({ageGroup})");
            foreach (var shown in pages.Where(p => page is null || p.Number == page))
            {
                output.WriteLine();
                output.WriteLine($"--- page {shown.Number} of {pages.Count} ---");
                output.WriteLine(Readable(story.IsTemplate, shown.Text));
            }

            return Ok;
        }
        catch (StoryFormatException ex)
        {
            error.WriteLine($"{storyKey}: {ex.Message}");
            return Failed;
        }
    }

    private static async Task<int> ListAsync(IStoryCatalog catalog, string? age, TextWriter output)
    {
        var stories = await catalog.ListAsync(age);
        output.WriteLine($"{"KEY",-28} {"AGE",-9} {"PAGES",5}  {"LANGUAGES",-9}  TITLE");
        foreach (var story in stories)
        {
            var (pages, problem) = Split(story);
            var count = pages is null ? "-" : pages.Value.Count.ToString(CultureInfo.InvariantCulture);
            var title = Readable(story.IsTemplate, story.Title) + (problem is null ? "" : $"  [{problem}]");
            output.WriteLine($"{story.Id,-28} {story.AgeGroup,-9} {count,5}  {Languages,-9}  {title}");
        }

        output.WriteLine($"{stories.Count} stories");
        return Ok;
    }

    // The shop's own rule: a story is implausible when no book size for its age can hold it.
    private static async Task<int> CheckAsync(IStoryCatalog catalog, TextWriter output)
    {
        var stories = await catalog.ListAsync(null);
        var findings = new List<(string Age, string Reason, string Line)>();
        foreach (var story in stories)
        {
            var (split, problem) = Split(story);
            if (split is not var (count, paragraphs))
            {
                findings.Add((story.AgeGroup, "Unreadable", $"{story.Id,-28} {story.AgeGroup,-9} {problem}"));
                continue;
            }

            if (BookSizes.Fitting(paragraphs, story.AgeGroup, Language).Count > 0)
            {
                continue;
            }

            var limit = BookSizes.MaxTextPages(story.AgeGroup);
            var reason = count > limit ? "TooLong" : "TooShort";
            findings.Add((story.AgeGroup, reason,
                $"{story.Id,-28} {story.AgeGroup,-9} {reason,-8} {count,5} pages (largest book: {limit}), "
                + $"{BookSizes.WordCount(paragraphs)} words"));
        }

        foreach (var finding in findings)
        {
            output.WriteLine(finding.Line);
        }

        output.WriteLine($"{findings.Count} of {stories.Count} stories fit no book size for their age label.");
        foreach (var group in findings.GroupBy(f => (f.Age, f.Reason)).OrderBy(g => g.Key.Age).ThenBy(g => g.Key.Reason))
        {
            output.WriteLine($"  {group.Key.Age} {group.Key.Reason}: {group.Count()}");
        }

        return Ok;
    }

    private static ((int Count, IReadOnlyList<string> Paragraphs)? Split, string? Problem) Split(StoryInfo story)
    {
        try
        {
            var paragraphs = StoryCleaner.Clean(story.Body, story.Title).Paragraphs;
            return ((PageSplitter.Split(paragraphs, story.AgeGroup).Count, paragraphs), null);
        }
        catch (StoryFormatException ex)
        {
            return (null, ex.Reason.ToString());
        }
    }

    private static string Readable(bool isTemplate, string text) =>
        isTemplate && ChildName.TryCreate(SampleName, out var name)
            ? Personaliser.Personalise(text, name, ChildWording.Neutral)
            : text;
}

using System.Diagnostics;
using System.Globalization;
using AIBookstore.Application.Stories;
using AIBookstore.Infrastructure.Stories;

namespace StoryTool;

/// <summary>What translate needs beyond the catalog.</summary>
public sealed record TranslationSetup(IAiClient Ai, StoryVariantWriter Writer);

/// <summary>
/// The command line of StoryTool. Exit codes: 0 done, 1 the command failed, 2 wrong usage or setup.
/// </summary>
public static partial class StoryToolApp
{
    private const int Ok = 0;
    private const int Failed = 1;
    private const int Usage = 2;

    // The language the book sizes of check are worked out for: that of the library.
    private const string Language = "en";

    // A model that does not answer is not asked about every story of the library.
    private const int MaxUnreachable = 3;

    // Stands in for the child, as on the shop's product page, so no token is ever printed.
    private const string SampleName = "Kim";

    private static readonly string[] AgeGroups = ["preschool", "class1-4", "age11-14", "age15-18"];

    private const string Help = """
        Usage: StoryTool <command>

          propose <storyKey> <protagonist>   Draft a name template for a story (needs Ollama).
          pages <storyKey> [--page n] [--age group]
                                             Print the story page by page, as split for the age
                                             group of the story, or for --age.
          list [--age group]                 List stories with page counts and languages
                                             (* = machine translated, not yet reviewed;
                                             ~n = n parts still in English).
                                             --age lists the stories of that age group only.
          translate (--key storyKey | --all) [--lang de|en] [--limit n] [--allow-partial]
                                             Translate stories with Ollama, shortest first,
                                             into the folder beside the library. Finished
                                             variants are skipped, so a run can be repeated.
                                             --lang is de unless given; --limit counts the
                                             stories translated in this run.
                                             --allow-partial keeps a paragraph in English when
                                             its translation is refused. A run without it
                                             translates such stories again; with it, only when
                                             --key names them.
          translate --revalidate [--lang de|en] [--key storyKey]
                                             Check the machine translations already there against
                                             their stories, without asking the model. Deletes those
                                             that fail and notes the source text on those that pass.
                                             Reviewed files are never touched.
          check                              Report stories that fit no book size for their age
                                             label. Changes nothing.
          write --lang de|en --age group --genre id --pages n [--interest id]... [--out folder]
                                             Write a new story with Ollama: outline, paragraphs,
                                             review. At most three --interest. Nothing is published.
                                             --provider claude --model <id> writes with the paid
                                             Anthropic API instead, for example claude-sonnet-5-6;
                                             needs ANTHROPIC_API_KEY or the user secret Anthropic:ApiKey.
          write --resume draft.json          Continue a draft of the output folder. Takes the same
                                             --provider and --model.
          --help                             Show this text.

        A story key is the path in the library without .txt, for example preschool/story-1.
        Age groups: preschool, class1-4, age11-14, age15-18.
        Run from inside the repository. Overrides: StoryLibrary__Path, StoryLibrary__VariantPath
        (default: the library path plus -variants), Ollama__BaseUrl, Ollama__Model,
        Ollama__ContextSize (translate and write: 8192), StoryWriter__OutputPath (write;
        default: story-drafts beside the library; never inside the library or variant folder).

        Exit codes: 0 done (also when check has findings), 1 the command failed
        (story not found or broken, no such page, a translation or writing failed), 2 wrong usage,
        request refused or setup.
        """;

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Func<IStoryCatalog?> catalog,
        Func<string, string, Task<int>> propose,
        Func<TranslationSetup?>? translation = null,
        Func<WriteSetup?>? writing = null,
        CancellationToken cancellation = default)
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
            case ["translate", .. var rest]:
                return ReadTranslateOptions(rest) is { } wanted
                    ? await WithCatalog(Translate(wanted))
                    : Wrong();
            case ["write", .. var rest]:
                if (ReadWriteOptions(rest) is not { } story)
                {
                    return Wrong();
                }

                WriteSetup? writer;
                try
                {
                    writer = writing?.Invoke();
                    if (writer is not null && story.ClaudeModel is { } paid)
                    {
                        writer = writer.Claude is { } claude ? writer with { Writer = claude(paid) } : null;
                    }
                }
                catch (ArgumentException ex)
                {
                    // A refused setting, such as a model address that is not local.
                    error.WriteLine(ex.Message);
                    return Usage;
                }

                if (writer is not null)
                {
                    return await WriteAsync(writer, story, output, error, cancellation);
                }

                error.WriteLine("Writing is not set up. Run StoryTool from inside the repository.");
                return Usage;
            default:
                return Wrong();
        }

        int Wrong()
        {
            error.WriteLine($"Wrong arguments: {(args.Length == 0 ? "no command" : string.Join(' ', args))}");
            error.WriteLine("Run StoryTool --help for the commands.");
            return Usage;
        }

        Func<IStoryCatalog, Task<int>> Translate(TranslateOptions options) => async found =>
        {
            if (translation?.Invoke() is { } setup)
            {
                return await TranslateAsync(found, setup, options, output, error);
            }

            error.WriteLine("Translation is not set up. Run StoryTool from inside the repository.");
            return Usage;
        };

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

    private sealed record TranslateOptions(string Language, string? Key, int? Limit, bool Revalidate, bool AllowPartial);

    // Exactly one of --key and --all, which --revalidate may leave out and which takes no --limit;
    // each option at most once; null if anything else is there.
    private static TranslateOptions? ReadTranslateOptions(string[] args)
    {
        string? language = null;
        string? key = null;
        int? limit = null;
        var all = false;
        var revalidate = false;
        var allowPartial = false;
        for (var i = 0; i < args.Length; i++)
        {
            var value = i + 1 < args.Length ? args[i + 1] : null;
            if (args[i] == "--revalidate" && !revalidate)
            {
                revalidate = true;
                continue;
            }

            if (args[i] == "--allow-partial" && !allowPartial)
            {
                allowPartial = true;
                continue;
            }

            if (args[i] == "--all" && !all)
            {
                all = true;
                continue;
            }

            if (args[i] == "--lang" && language is null && value is not null && StoryVariants.Languages.Contains(value))
            {
                language = value;
            }
            else if (args[i] == "--key" && key is null && value is not null && !value.StartsWith('-'))
            {
                key = value;
            }
            else if (args[i] == "--limit" && limit is null
                && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number > 0)
            {
                limit = number;
            }
            else
            {
                return null;
            }

            i++;
        }

        var valid = revalidate ? limit is null && !allowPartial && !(all && key is not null) : all == (key is null);
        return valid ? new TranslateOptions(language ?? "de", key, limit, revalidate, allowPartial) : null;
    }

    private static async Task<int> TranslateAsync(
        IStoryCatalog catalog, TranslationSetup setup, TranslateOptions options, TextWriter output, TextWriter error)
    {
        var stories = (await catalog.ListAsync(null))
            .Where(s => options.Key is null || s.Id == options.Key)
            .Select(s => (Info: s, Words: BookSizes.WordCount([s.Body.ReplaceLineEndings("\n")])))
            .OrderBy(s => s.Words)
            .ThenBy(s => s.Info.Id, StringComparer.Ordinal)
            .ToList();
        if (options.Key is not null && stories.Count == 0)
        {
            error.WriteLine($"Story not found: {options.Key}");
            return Failed;
        }

        if (options.Revalidate)
        {
            return await RevalidateAsync(
                catalog, setup.Writer, stories.Select(s => s.Info.Id), options.Language, output, error);
        }

        var open = new List<(StoryInfo Info, int Words, string Text)>();
        foreach (var (info, words) in stories)
        {
            if (await catalog.ReadAsync(info.Id) is { } text
                && !await IsFinishedAsync(catalog, setup.Writer, info.Id, text, options))
            {
                open.Add((info, words, text));
            }
        }

        var batch = open.Take(options.Limit ?? open.Count).ToList();
        var left = batch.Sum(s => (long)s.Words);
        output.WriteLine(
            $"{batch.Count} stories to translate into {options.Language}, {left} words; {stories.Count - open.Count} already done.");

        var translator = new StoryTranslator(setup.Ai);
        var run = Stopwatch.StartNew();
        var (done, failed, unreachable) = (0, 0, 0);
        var wordsDone = 0L;
        foreach (var (info, words, text) in batch)
        {
            var timer = Stopwatch.StartNew();
            left -= words;
            try
            {
                var variant = await translator.TranslateAsync(text, options.Language, options.AllowPartial);
                unreachable = 0;
                var english = StoryParser.Parse(variant).Untranslated;

                // A new attempt never replaces a partial translation with a worse one.
                if (english.Count > 0 && await setup.Writer.ReadAsync(info.Id, options.Language) is { } before
                    && IsUsable(text, before, options.Language) is { Count: > 0 } kept && english.Count > kept.Count)
                {
                    output.WriteLine($"{info.Id}: the new translation leaves more in English, the old one is kept.");
                    continue;
                }

                if (!await setup.Writer.WriteAsync(info.Id, options.Language, variant))
                {
                    output.WriteLine($"{info.Id}: reviewed in the meantime, left as it is.");
                    continue;
                }

                done++;
                wordsDone += words;
                var rate = wordsDone / Math.Max(run.Elapsed.TotalSeconds, 0.001);
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"[{done + failed}/{batch.Count}] {info.Id}: {words} words in {timer.Elapsed.TotalSeconds:0} s, "
                    + $"{rate:0.0} words/s, about {left / Math.Max(rate, 0.001) / 3600:0.0} h left"));
                if (english.Count > 0)
                {
                    output.WriteLine($"{info.Id}: {english.Count} paragraph(s) left in the original: {string.Join(',', english)}");
                }
            }
            catch (Exception ex) when (ex is StoryTranslationException or StoryFormatException
                or HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
            {
                failed++;
                // Only a reason, never story text.
                var reason = ex switch
                {
                    StoryTranslationException refused => refused.Reason.ToString(),
                    StoryFormatException broken => broken.Reason.ToString(),
                    TaskCanceledException => "Timeout",
                    HttpRequestException => "ModelUnreachable",
                    _ => ex.GetType().Name
                };
                error.WriteLine($"{info.Id}: {reason}");
                unreachable = ex is HttpRequestException ? unreachable + 1 : 0;
                if (unreachable == MaxUnreachable)
                {
                    error.WriteLine("Stopped: the model cannot be reached.");
                    break;
                }
            }
        }

        output.WriteLine($"{done} translated, {failed} failed, {open.Count - done} still open.");
        return failed == 0 ? Ok : Failed;
    }

    // The rules of a new translation, applied to the machine translations already there.
    private static async Task<int> RevalidateAsync(
        IStoryCatalog catalog, StoryVariantWriter writer, IEnumerable<string> ids, string language,
        TextWriter output, TextWriter error)
    {
        var (passed, deleted, reviewed, other, failed) = (0, 0, 0, 0, 0);
        foreach (var id in ids.Order(StringComparer.Ordinal))
        {
            try
            {
                if (await writer.ReadAsync(id, language) is not { } file || await catalog.ReadAsync(id) is not { } text)
                {
                    continue;
                }

                if (writer.IsReviewed(id, language))
                {
                    reviewed++;
                    continue;
                }

                // Only what says it is a machine translation is ours to delete.
                var lines = file.ReplaceLineEndings("\n").Split('\n').ToList();
                var separator = lines.FindIndex(l => l.Trim() == "---");
                var source = StoryParser.Parse(text);
                if (separator < 0 || !lines.Take(separator).Any(l => l.Trim() == "TRANSLATION: machine")
                    || source.Language == language)
                {
                    other++;
                    continue;
                }

                var hash = StoryVariants.SourceHash(source);
                if (Refusal(source, hash, file, language) is { } reason)
                {
                    if (writer.Delete(id, language))
                    {
                        deleted++;
                        output.WriteLine($"{id}: {reason}, deleted.");
                    }
                    else
                    {
                        reviewed++;
                    }

                    continue;
                }

                if (StoryParser.Parse(file).SourceHash.Length == 0)
                {
                    lines.Insert(separator, "SOURCE: " + hash);
                    if (!await writer.WriteAsync(id, language, string.Join('\n', lines)))
                    {
                        reviewed++;
                        continue;
                    }
                }

                passed++;
            }
            catch (Exception ex) when (ex is StoryFormatException or IOException or UnauthorizedAccessException)
            {
                failed++;
                error.WriteLine($"{id}: {ex.GetType().Name}");
            }
        }

        output.WriteLine($"{passed} passed, {deleted} deleted, {reviewed} reviewed, {other} left alone.");
        return failed == 0 ? Ok : Failed;
    }

    // Why a stored machine translation is not good enough, or null.
    private static string? Refusal(ParsedStory source, string hash, string file, string language)
    {
        ParsedStory variant;
        try
        {
            variant = StoryParser.Parse(file);
        }
        catch (StoryFormatException broken)
        {
            return broken.Reason.ToString();
        }

        if (variant.SourceHash.Length > 0 && variant.SourceHash != hash)
        {
            return "Stale";
        }

        return variant.Language != language || variant.AgeGroup != source.AgeGroup || variant.IsTemplate != source.IsTemplate
            ? "WrongHeader"
            : StoryTranslator.Validate(source, variant, language)?.ToString();
    }

    // The parts a stored variant leaves in the original, or null if the shop would not show it.
    private static IReadOnlyList<int>? IsUsable(string text, string file, string language)
    {
        try
        {
            var picked = StoryVariants.Pick(StoryParser.Parse(text), StoryParser.Parse(file), language);
            return picked.Translation == StoryTranslation.Fallback ? null : picked.Story.Untranslated;
        }
        catch (StoryFormatException)
        {
            return null;
        }
    }

    // Done, or approved by a person and therefore not ours to replace. A partial machine
    // translation is tried again by a strict run, or when its key is named.
    private static async Task<bool> IsFinishedAsync(
        IStoryCatalog catalog, StoryVariantWriter writer, string id, string text, TranslateOptions options)
    {
        var language = options.Language;
        try
        {
            var variant = await catalog.ReadVariantAsync(id, language);
            var picked = StoryVariants.Pick(StoryParser.Parse(text), variant, language);
            var retry = picked.Story.Untranslated.Count > 0 && (!options.AllowPartial || options.Key is not null);
            return (picked.Translation != StoryTranslation.Fallback && !retry) || writer.IsReviewed(id, language);
        }
        catch (StoryFormatException)
        {
            return false;
        }
    }

    // "en", plus every variant the shop would show; * marks an unreviewed machine translation.
    private static async Task<string> LanguagesAsync(IStoryCatalog catalog, StoryInfo story)
    {
        var languages = new List<string> { story.Language };
        if (await catalog.ReadAsync(story.Id) is { } text)
        {
            var original = StoryParser.Parse(text);
            foreach (var language in StoryVariants.Languages.Where(l => l != story.Language))
            {
                var variant = await catalog.ReadVariantAsync(story.Id, language);
                var (shown, translation) = StoryVariants.Pick(original, variant, language);
                if (translation != StoryTranslation.Fallback)
                {
                    var left = shown.Untranslated.Count;
                    languages.Add(language + (translation == StoryTranslation.Machine ? "*" : string.Empty)
                        + (left > 0 ? $"~{left}" : string.Empty));
                }
            }
        }

        return string.Join(',', languages);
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
            var languages = await LanguagesAsync(catalog, story);
            output.WriteLine($"{story.Id,-28} {story.AgeGroup,-9} {count,5}  {languages,-9}  {title}");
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

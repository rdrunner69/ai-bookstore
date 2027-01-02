using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AIBookstore.Application.Stories;
using AIBookstore.Application.Writing;

namespace StoryTool;

/// <summary>What write needs. Forbidden are the folders no draft may be written into.</summary>
public sealed record WriteSetup(
    IStoryWriter Writer,
    IStoryGenreCatalog Genres,
    string OutputFolder,
    IReadOnlyList<string> Forbidden,
    TimeProvider Clock)
{
    /// <summary>Moves a saved temporary file over the draft. Replaced in tests.</summary>
    /// <summary>Printed before a run on the local model. Null prints nothing.</summary>
    public string? LocalModel { get; init; }

    /// <summary>The writer for --provider claude, by model name. Null if not set up.</summary>
    public Func<string, IStoryWriter>? Claude { get; init; }

    public Action<string, string> Move { get; init; } = (source, destination) => File.Move(source, destination, overwrite: true);
}

// write, design section 13. Drafts are for a person to read; nothing is published.
public static partial class StoryToolApp
{
    private const string DraftEnding = ".draft.json";
    private const string ReviewEnding = ".review.txt";
    private const string StoryEnding = ".txt";

    private static readonly JsonSerializerOptions DraftJson = new() { WriteIndented = true };

    // Request is null exactly when Resume is set.
    private sealed record WriteOptions(StoryRequest? Request, string? Out, string? Resume)
    {
        /// <summary>The Claude model asked for; null is the local model.</summary>
        public string? ClaudeModel { get; init; }
    }

    /// <summary>One line about one model reply, with no story text.</summary>
    public static string AttemptLine(StoryAttempt attempt) => string.Create(CultureInfo.InvariantCulture,
        $"attempt {attempt.Stage} {attempt.Attempt}: {OneLine(attempt.Reason ?? "accepted")} ({attempt.Duration.TotalSeconds:0.0} s)");

    // --resume alone, or all of --lang --age --genre --pages once; null if anything else is there.
    private static WriteOptions? ReadWriteOptions(string[] args)
    {
        var values = new Dictionary<string, string>();
        var interests = new List<string>();
        for (var i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || args[i + 1].Length == 0 || args[i + 1].StartsWith('-'))
            {
                return null;
            }

            if (args[i] == "--interest")
            {
                interests.Add(args[i + 1]);
            }
            else if (args[i] is not ("--lang" or "--age" or "--genre" or "--pages" or "--out" or "--resume"
                    or "--provider" or "--model")
                || !values.TryAdd(args[i], args[i + 1]))
            {
                return null;
            }
        }

        // --model names the Claude model and only that; the local one is set by Ollama__Model.
        values.Remove("--provider", out var provider);
        values.Remove("--model", out var model);
        if (provider is not (null or "ollama" or "claude") || (provider == "claude") != (model is not null))
        {
            return null;
        }

        if (values.TryGetValue("--resume", out var resume))
        {
            return values.Count == 1 && interests.Count == 0
                ? new WriteOptions(null, null, resume) { ClaudeModel = model }
                : null;
        }

        return values.TryGetValue("--lang", out var language)
            && values.TryGetValue("--age", out var age)
            && values.TryGetValue("--genre", out var genre)
            && values.TryGetValue("--pages", out var count)
            && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var pages)
            ? new WriteOptions(
                new StoryRequest(language, age, genre, pages, interests), values.GetValueOrDefault("--out"), null)
            {
                ClaudeModel = model
            }
            : null;
    }

    private static async Task<int> WriteAsync(
        WriteSetup setup, WriteOptions options, TextWriter output, TextWriter error, CancellationToken ct)
    {
        string folder;
        try
        {
            var wanted = options.Out ?? setup.OutputFolder;
            folder = FullFolder(wanted);
            var target = OutputFolder.Resolve(folder);
            if (new[] { wanted, folder, target }.Any(OutputFolder.IsDeviceOrNetwork))
            {
                error.WriteLine($"Drafts need a local folder, not a device or network path: {folder}");
                return Usage;
            }

            if (setup.Forbidden.Any(f => IsInside(target, OutputFolder.Resolve(f))))
            {
                error.WriteLine($"Drafts must not be written into the story library or its variants: {folder}");
                return Usage;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException
            or UnauthorizedAccessException)
        {
            error.WriteLine($"Not a usable output folder: {ex.Message}");
            return Usage;
        }

        if (options.ClaudeModel is { } paid)
        {
            output.WriteLine($"Model: {paid} (Anthropic API, paid)");
        }
        else if (setup.LocalModel is { } local)
        {
            output.WriteLine($"Model: {local}");
        }

        // Set as soon as there is a draft file to continue from.
        string? saved = null;
        try
        {
            StoryDraft draft;
            string stem;
            if (options.Resume is { } resume)
            {
                var path = Path.GetFullPath(resume);
                if (!path.EndsWith(DraftEnding, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase))
                {
                    error.WriteLine($"Not a draft file of the output folder {folder}: {path}");
                    return Failed;
                }

                if (await LoadAsync(path, ct) is not { } loaded)
                {
                    error.WriteLine($"Not a readable draft: {path}");
                    return Failed;
                }

                draft = loaded;
                stem = path[..^DraftEnding.Length];
                saved = path;
            }
            else
            {
                var request = options.Request!;
                try
                {
                    draft = await setup.Writer.CreateOutlineAsync(request, ct);
                }
                catch (ArgumentException ex)
                {
                    Refused(setup.Genres, request, ex.Message, error);
                    return Usage;
                }

                Directory.CreateDirectory(folder);
                stem = FreeStem(folder, setup.Clock, request);
                await SaveAsync(setup.Move, stem + DraftEnding, draft);
                saved = stem + DraftEnding;
            }

            while (!draft.IsComplete)
            {
                var timer = Stopwatch.StartNew();
                draft = await setup.Writer.WriteNextParagraphAsync(draft, ct);
                await SaveAsync(setup.Move, stem + DraftEnding, draft);
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"paragraph {draft.Paragraphs.Count}/{draft.ParagraphCount}, {timer.Elapsed.TotalSeconds:0} s"));
            }

            var findings = await setup.Writer.ReviewAsync(draft, ct);
            var notes = draft.Warnings.Select(WarningLine).Concat(findings.Select(FindingLine)).ToList();
            foreach (var note in notes)
            {
                output.WriteLine(note);
            }

            // Saved before Finish, so that the review survives a rejected story.
            await File.WriteAllLinesAsync(stem + ReviewEnding, notes, ct);

            var story = await setup.Writer.Finish(draft, ct);
            var size = $"Book: {story.Plan.Pages.Count} pages";
            output.WriteLine(size);
            await File.WriteAllLinesAsync(stem + ReviewEnding, notes.Append(size), ct);
            await File.WriteAllTextAsync(stem + StoryEnding, story.FileText, ct);

            output.WriteLine($"Files: {stem + DraftEnding}, {stem + ReviewEnding}, {stem + StoryEnding}");
            return Ok;
        }
        catch (Exception ex) when (ex is StoryWritingException or HttpRequestException or OperationCanceledException
            or IOException or UnauthorizedAccessException or AiProviderException)
        {
            error.WriteLine(ex switch
            {
                StoryWritingException failed => FailureLine(failed),
                OperationCanceledException => ct.IsCancellationRequested ? "Cancelled." : "The model did not answer in time.",
                HttpRequestException => $"The model cannot be reached: {ex.Message}",
                _ => ex.Message
            });
            if (saved is not null)
            {
                error.WriteLine(ResumeLine(saved, options.Out is null ? null : folder)
                    + (options.ClaudeModel is null ? "" : $" --provider claude --model {options.ClaudeModel}"));
            }

            return Failed;
        }
    }

    // A later --resume accepts only the folder in force, so after --out that folder has to be set.
    private static string ResumeLine(string draft, string? chosenFolder) =>
        (chosenFolder is null ? "Resume: " : $"Resume, with StoryWriter__OutputPath={Quoted(chosenFolder)} set: ")
        + $"StoryTool write --resume {Quoted(draft)}";

    private static string Quoted(string path) => path.Contains(' ') ? $"\"{path}\"" : path;

    private static string FullFolder(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Whole segments only: story-library-x is not inside story-library.
    private static bool IsInside(string folder, string parent) =>
        string.Equals(folder, parent, StringComparison.OrdinalIgnoreCase)
        || folder.StartsWith(
            Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static void Refused(IStoryGenreCatalog catalog, StoryRequest request, string message, TextWriter error)
    {
        error.WriteLine(message);
        if (catalog.Genres.All(g => g.Id != request.GenreId) || request.InterestIds.Except(catalog.Interests).Any())
        {
            error.WriteLine($"Genres: {string.Join(", ", catalog.Genres.Select(g => g.Id))}");
            error.WriteLine($"Interests: {string.Join(", ", catalog.Interests)}");
        }
    }

    // The path without an ending, of a stem none of whose three files exists.
    private static string FreeStem(string folder, TimeProvider clock, StoryRequest request)
    {
        var time = clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var first = Path.Combine(folder, $"{time}-{request.GenreId}-{request.AgeGroup}-{request.Language}");
        var stem = first;
        for (var number = 2;
            new[] { DraftEnding, ReviewEnding, StoryEnding }.Any(ending => File.Exists(stem + ending));
            number++)
        {
            stem = $"{first}-{number}";
        }

        return stem;
    }

    // Through a temporary file, so that an interrupted save cannot damage the draft. Never cancelled:
    // the paragraph is already paid for.
    private static async Task SaveAsync(Action<string, string> move, string path, StoryDraft draft)
    {
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(draft, DraftJson));
        await ReplaceAsync(move, temporary, path);
    }

    // Windows refuses the move while another process, such as a virus scanner, briefly holds either file.
    // Waits 20, 40, 80, 160 and 320 ms; the sixth failure is reported and the source file is kept.
    private static async Task ReplaceAsync(Action<string, string> move, string source, string destination)
    {
        const int attempts = 6;
        var delay = TimeSpan.FromMilliseconds(20);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                move(source, destination);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == attempts)
                {
                    throw new IOException($"{ex.Message} The new draft is kept in {source}", ex);
                }

                await Task.Delay(delay);
                delay *= 2;
            }
        }
    }

    // Null if the file is not a whole draft.
    private static async Task<StoryDraft?> LoadAsync(string path, CancellationToken ct)
    {
        var text = await File.ReadAllTextAsync(path, ct);
        try
        {
            var draft = JsonSerializer.Deserialize<StoryDraft>(text, DraftJson);
            if (draft is null || !WholeDraft.Check(draft))
            {
                return null;
            }

            // Also refuses an unknown age group or language.
            return draft.Paragraphs.Count <= draft.ParagraphCount ? draft : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return null;
        }
    }

    // Warnings count paragraphs from 0, findings from 1; both are printed from 1.
    private static string WarningLine(StoryWarning warning) =>
        $"WARNING {warning.Code} "
        + (warning.Paragraph is { } index ? $"paragraph {index + 1}" : "story")
        + (warning.EventId is null ? "" : $" (event {OneLine(warning.EventId)})");

    private static string FindingLine(ReviewFinding finding) =>
        "REVIEW "
        + (finding.Paragraph == 0 ? "story" : $"paragraph {finding.Paragraph}")
        + $": {OneLine(finding.Problem).Replace("{name}", SampleName)}";

    private static string FailureLine(StoryWritingException failed) =>
        $"Writing failed: {OneLine(failed.Reason)}, stage {failed.Stage}"
        + (failed.EventId is null ? "" : $", event {OneLine(failed.EventId)}")
        + (failed.ParagraphIndex is { } index ? $", paragraph {index + 1}" : "");

    // For model output: one line and no control characters.
    private static string OneLine(string? text) => string.Concat(
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(c => !char.IsControl(c)));
}

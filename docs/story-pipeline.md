# Story pipeline design (M5, #33)

Story text file -> personalised, illustrated PDF. Covers #35 to #38. #34 (age review) must be done before any library story is shown to parents.

## 1. Flow and layout

`file -> parse -> clean -> split into pages (+ art note) -> personalise -> images -> PDF`

Processing runs on the unpersonalised text, so pages, art notes and pictures never depend on the child's name.

| Where | Content |
|---|---|
| `Application/Stories/` | `StoryParser`, `StoryCleaner`, `PageSplitter`, `Personaliser`, `BookService`, contracts. Pure code, **no package references** (logging test T60) |
| `Infrastructure/Stories/` | `FileStoryCatalog`, `PlaceholderImageGenerator`, `QuestPdfBookRenderer`, `AddBookProduction(config)` |
| `tools/AIBookstore.StoryTool/` | console app, added to `AIBookstore.sln` |

There is no Domain project yet, so types stay in Application. The existing `Story` entity and repository are not changed. Validation is plain code, not FluentValidation, because of the package rule.

## 2. Input and processing

Header lines `TITLE:`, `TAGS:`, `AGE:`, then `---`, then the body. 328 of 334 library files match this exactly. Six (age15-18) have a title running over several lines: take the first non-empty title line and ignore continuation lines. A missing `TITLE`, `AGE` or `---`, or an empty body, is a `StoryFormatException` with a reason code.

**Clean:** read UTF-8 (BOM allowed); normalise line endings; join hard-wrapped lines into paragraphs (blank line separates); collapse repeated spaces; drop a leading story number, repeated title or `CHAPTER X` line. Add a warning if the text contains "Project Gutenberg". Source files are never modified.

**Split:** whole paragraphs up to a word limit by age: preschool 40, class1-4 90, age11-14 200, age15-18 300. A longer paragraph splits at sentence ends; a longer single sentence stays whole and the renderer may flow it onto a second sheet. A line `[page]` forces a break. Some library texts are very long (up to 279 KB): more than 60 pages is a warning in `process` and a refusal in `book`.

**Art note:** one per page. Templates give it as `[art: a fox by a frozen pond]`. Without one, use the first sentence of the page, cut to 200 characters. Art lines are removed from the story text and may not contain `{` or `}`, so a name can never reach an image prompt.

## 3. Personalisation

Only **new templated stories** are personalised. Classics can be processed and printed unchanged.

Templates use the same file format plus a header line `KIND: template`. Two tokens:

- `{name}`: the child's name.
- `{boy|girl|neutral}`: exactly three options, in that order: `{he|she|they}`, `{he is|she is|they are}`, `{his|her|their}`.

The author writes whole phrases, so there is no grammar engine. Any other brace use is a format error at load time, not at order time. Substitution is a single pass. Token-bearing text counts as its longest option when splitting.

Why not rewrite classics automatically: "he" may mean the hero, the wolf or the father, and software cannot reliably tell; neutral "they" breaks verb agreement; prince, son, brother and king carry gender outside pronouns; many tales contain death or cruelty that becomes far worse with the reader's own child in the role; and a language-model rewrite differs every run, needs human review each time and would hand the name to a model.

## 4. Child's name (personal data)

- `ChildName` is a small class, not a string. `TryCreate` accepts 1-30 characters after trimming: letters, combining marks, spaces, hyphens, apostrophes. `ToString()` returns `***`; the value is read only through `Reveal()` (a method, so destructuring and JSON serialisation do not see it).
- Never log the name, the request, personalised text or the PDF, in any mode. No name in exceptions, file names, URLs, image prompts, cache keys or PDF metadata.
- Never print or log `ex.Message` from personalising or rendering: library messages can quote page text. Report the exception type only.
- Guest personalising: not stored in any database. A child profile saved in a signed-in account stores the nickname encrypted, only with the parent's consent (`store-v2-design.md` section 2).
- For guests the name lives for one request; the PDF goes to a caller-supplied stream. .NET cannot reliably wipe strings, so we only drop references.
- Web (#42, #43): send by POST, never in a query string; `Cache-Control: no-store` on preview and download; no server copy by default.
- The tool reads the name from a prompt or redirected stdin, never an argument (shell history, process list). Its output file is the parent's to delete.
- Tests and examples use invented names.

## 5. Contracts (web and tool call these)

All in `AIBookstore.Application.Stories`, registered by `AddBookProduction`.

```csharp
public enum ChildWording { Boy, Girl, Neutral }

public sealed record StoryInfo(string Id, string Title, string AgeGroup, bool IsTemplate);
public sealed record StoryPage(int Number, string Text, string ArtNote);
public sealed record BookRequest(string StoryId, ChildName Name, ChildWording Wording);
public sealed record Book(string Title, ChildName? Name, IReadOnlyList<BookPage> Pages);
public sealed record BookPage(int Number, string Text, GeneratedImage Image);

public interface IStoryCatalog
{
    Task<IReadOnlyList<StoryInfo>> ListAsync(string? ageGroup, CancellationToken ct = default);
    Task<string?> ReadAsync(string storyId, CancellationToken ct = default);   // raw file text
}

public interface IBookService
{
    Task<Book> PreviewAsync(BookRequest request, int maxPages, CancellationToken ct = default);
    Task CreatePdfAsync(BookRequest request, Stream output, CancellationToken ct = default);
}

public sealed record ImageRequest(string Prompt, ChildWording Wording, string AgeGroup, int Seed);
public sealed record GeneratedImage(byte[] Data, string MediaType);   // image/svg+xml or image/png

public interface IImageGenerator
{
    Task<GeneratedImage> GenerateAsync(ImageRequest request, CancellationToken ct = default);
}

public interface IBookRenderer
{
    Task RenderAsync(Book book, Stream output, CancellationToken ct = default);
}
```

`StoryId` is the path under the library root without `.txt` (`preschool/story-1`). Reject ids that resolve outside the root. Unknown ids throw `StoryNotFoundException`. A request for a non-template story throws `NotPersonalisableException`. The web app offers only `IsTemplate` stories for personalising. Settings: `Stories:LibraryPath`, `Stories:TemplatePath`.

**Images:** the placeholder returns a deterministic SVG (colour from the seed, page number, no text from the story), so no imaging package is needed. `Seed` comes from story id and page number using a stable hash, not `GetHashCode`. Images are generated one at a time; a failure fails the book. A local model comes later behind the same seam, registered with `AddHttpClient<IImageGenerator, ...>`, so the existing handler in `logging-design.md` section 4 logs each call without prompt or body. An SDK without an `HttpClient` hook is wrapped in `IOutboundCallLogger.TrackAsync`. Never both.

## 6. PDF (#38)

QuestPDF, A4 portrait: **cover** (title, "A story for {name}", picture), **dedication** ("This book is for {name}"), **story pages** (picture on top, text below, larger type for younger ages, page number). Classics use the same layout without name or dedication. Debug overlays and the QuestPDF preview app are not used with real names. Font coverage for names outside Latin script must be checked by test.

**Licence condition:** the Community licence is free for individuals and for businesses with annual gross revenue under USD 1,000,000 (also charities, academic institutions, open-source projects). Public-sector bodies and publicly traded companies are not eligible. After crossing the limit there is a 90-day period to buy a paid licence or stop using it. Code must set `QuestPDF.Settings.License = LicenseType.Community`, which declares that we qualify. Source: https://www.questpdf.com/license/community.html (read 2026-12-31; recheck for the pinned version).

## 7. Command line tool

```
dotnet run --project tools/AIBookstore.StoryTool -- process <storyId> [--out pages.json]
dotnet run --project tools/AIBookstore.StoryTool -- book <storyId> --wording girl|boy|neutral --out book.pdf
```

`process` (#36) writes pages, art notes and warnings. `book` (#38) prompts for the name for templates. It writes to a temporary file beside the target and renames it, deleting it on failure or cancel. Exit codes: 0 ok, 1 usage, 2 story not found or invalid, 3 failure. Logging uses `AddAppLogging` and `ILogService<T>`: story id, page count and duration only.

## 8. Test list (TDD: one slice = red, then green)

Build order: #36, #35, #37, #38. A = Application.Tests, I = Infrastructure.Tests, S = new StoryTool.Tests. Use small fixtures written for the tests; no network.

**#36 processing**
1. (A) Parser returns title, tags, age and body; accepts BOM and CRLF.
2. (A) Multi-line title keeps the first line; missing header part or empty body gives a reason code.
3. (A) Cleaner joins wrapped lines, keeps paragraphs, collapses spaces.
4. (A) Cleaner drops number, repeated title and chapter lines; warns on "Project Gutenberg".
5. (A) Splitter respects each age limit; no words lost or reordered.
6. (A) Long paragraph splits at sentences; oversized sentence stays whole; `[page]` forces a break.
7. (A) Art note from `[art:]`, else first sentence cut to 200; braces rejected.
8. (I) Catalog lists and reads files, filters by age, rejects traversal, returns null for unknown id, skips and reports a bad file.
9. (S) `process` writes JSON; exit codes for usage, missing and invalid story.

**#35 templates**
10. (A) `ChildName` accepts accented, hyphenated and apostrophe names; rejects blank, over 30, digits, braces.
11. (A) `ToString`, interpolation, JSON and `BookRequest.ToString()` never contain the name.
12. (A) `{name}` and three-way tokens for all three wordings; single pass.
13. (A) Unknown token, two or four options, unbalanced brace: format error at load.
14. (A) Classic gives `NotPersonalisableException`; pages and art notes are identical for two different names.
15. (A) At least one real template loads, and renders with no brace left in each wording.

**#37 images**
16. (I) Placeholder returns well-formed SVG; same request gives same bytes, different seed differs.
17. (I) Cancelled token throws; no story text in the SVG.
18. (A) `BookService` asks once per page in order, with a stable seed and no name in any request.
19. (A) Generator failure or cancellation passes through; `PreviewAsync` generates only `maxPages`.

**#38 PDF**
20. (I) Output starts with `%PDF`; cancellation writes nothing.
21. (I) Page count is cover + dedication + story pages (short fixture); classic has no dedication.
22. (I) SVG and PNG images both render; a long page overflows without error.
23. (I) Name with non-ASCII letters renders with glyph checking on; PDF metadata has no name.
24. (I) `AddBookProduction` resolves all contracts and sets the licence.
25. (A) Over 60 pages is refused before any image is generated.
26. (S) `book` reads the name from stdin, has no name option, leaves no partial file on failure.
27. (S) In `Debug` mode, success and forced failure leave the name in no log event, stdout or stderr.

## 9. Open questions for the owner

1. QuestPDF: do we qualify for the Community licence (section 6)? Needed before #38.
2. Language of the first books: English only, or German too? This affects templates and tokens.
3. Who writes and approves the templates, how many first, and may they live in the repository (`content/templates`, proposed)?
4. Where do the library texts come from? Files are tagged public-domain, but the age15-18 chapter texts and any translations need their source confirmed before sale.
5. Book format: A4 for home printing (assumed), or a print-shop size with bleed?
6. Should the web app ever keep a finished PDF (for re-download)? If so, how long? Default here: not at all.
7. Is a free-text dedication wanted? It would be more personal data. Default: fixed sentence.
8. Which local image model, and may it be downloaded (#37, later step)?


## Decisions for #36

- Catalog: unknown ids and path traversal return null. A bad file is skipped with one Warning.
- Header: missing TAGS means no tags. An AGE outside the four library groups counts as MissingAge.
- Cleaner: a repeated title matches ignoring case and punctuation. Lines starting `CHAPTER` plus a number or Roman numeral are dropped, whatever follows. `[art:]` and `[page]` lines stay separate paragraphs.
- Splitter: a word is a whitespace-separated token. A sentence ends at `.`, `!` or `?`, plus any closing quote, before whitespace. Art lines do not count towards the word limit.
- Art note: the first `[art:]` line on a page wins. The 200 character cut falls on a word boundary. Braces are rejected in `[art:]` lines only.
- The 60 page warning belongs to the command line tool.

## Decisions for #35

- Braces: only `{name}` (case-sensitive) or `{a|b|c}` with three non-blank options. No nesting. A `|` outside braces is ordinary text. Title and body are both validated.
- `StoryParser.Parse` validates templates on load.
- Name: NFC-normalised and trimmed, 1 to 30 characters with at least one letter; letters, plain space, hyphen and apostrophes only.
- Art notes never carry the name: `{name}` becomes "the child" and wording tokens use the neutral option. Personalising changes page text only.
- Page-level `Personalise` throws `NotPersonalisableException` for a story that is not a template.
- Templates live in `content/templates` (pending owner approval).
- Correction: names may also contain combining marks that follow a letter (needed for names such as Hindi ones). Marks without a preceding letter are rejected.

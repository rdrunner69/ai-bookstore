# StoryWriter design (#65, slice 2)

Input: `story-structure.md` (age rules, lengths, genre beats) and the code on `feat/story-writer`.
No implementation here. Numbers come from `story-structure.md` and are tuned by testing.

## 1. Assumptions (owner decision open)

| # | Assumption | If the owner decides otherwise |
|---|---|---|
| A1 | The genre list of `story-structure.md` section 4 is the default of a replaceable configuration (`IStoryGenreCatalog`). No genre is an enum or a branch in code. Interests work the same way. | Change configuration only. |
| A2 | German neutral wording is done by rephrasing with `{name}` instead of pronouns. | Prompt rules change, and probably `Personaliser`. |
| A3 | Design choice that follows from A2: version 1 writes **no** `{boy\|girl\|neutral}` tokens in either language. A token option cannot contain `{name}` (`Personaliser` allows no nested braces). One text therefore serves all three wordings. | English tokens become a later slice (the template tools can add them). |
| A4 | Age themes and avoid lists of `story-structure.md` section 3.2 apply as written. | Change configuration only. |

## 2. Scope

In: outline, paragraph writing, tracking, checks, story text in the existing file format, book size check.
Out: web page, publishing, database tables, pictures, wording tokens, translation (write each language directly).
Nothing is published. The result is a draft that a person must review.

**Privacy.** The model only ever sees the literal `{name}`. `StoryRequest` has no name field and **no free text**: every value is a closed choice. The hero's name is set by code to `{name}`; the model is not asked for it.

## 3. Placement

| Project | New |
|---|---|
| `AIBookstore.Application/Writing/` | contracts, models, `StoryWriter`, `OutlineValidator`, `KnowledgeState`, `ParagraphChecks`, `WordBudget`, `StoryRenderer`, prompts |
| `AIBookstore.Infrastructure` | temperature in `OllamaAiClient`; `AddStoryWriter(configuration)` in `DependencyInjection.cs`, next to `AddTemplateProposals`; genre configuration loader |

`Application` gets no new package reference. `PageSplitter.WordLimit`, `PageSplitter.CountWords`, `BookSizes.Allowed` and `BookPlanner.Plan` are reused. The German page limit (`BookPlanner.WordLimit`, private) becomes `internal` so there is one rule.

## 4. Temperature on the IAiClient seam

A second method with its own name and a default body:

```csharp
public interface IAiClient
{
    Task<string> CompleteJsonAsync(string instruction, string data, string schema, CancellationToken ct = default); // unchanged

    // temperature 0..2. A client that cannot vary it refuses instead of silently ignoring it.
    Task<string> CompleteJsonAtAsync(string instruction, string data, string schema, double temperature,
        CancellationToken ct = default)
        => temperature == 0
            ? CompleteJsonAsync(instruction, data, schema, ct)
            : throw new NotSupportedException("This AI client has a fixed temperature.");
}
```

- `StoryTranslator`, `TemplateProposalService` and the test fakes compile and behave as before.
- A separate name avoids an ambiguous overload for tests that look the method up by name (`Seam.Call`).
- `OllamaAiClient` overrides it; its old method calls it with 0. `num_ctx`, `num_predict`, `think` and the local-only rules do not change.
- Outside 0..2 (or NaN): `ArgumentOutOfRangeException`, nothing sent.

## 5. Interfaces

```csharp
public interface IStoryWriter
{
    // Skeleton call, then one call per genre beat. Returns a validated outline.
    Task<StoryDraft> CreateOutlineAsync(StoryRequest request, CancellationToken ct = default);

    // Writes exactly the next unwritten paragraph and returns a new draft. The input is not changed.
    Task<StoryDraft> WriteNextParagraphAsync(StoryDraft draft, CancellationToken ct = default);

    // Temperature 0; a long story is reviewed in parts. Findings are warnings; text is not changed.
    Task<IReadOnlyList<ReviewFinding>> ReviewAsync(StoryDraft draft, CancellationToken ct = default);

    // No model call. Renders the file text and runs BookPlanner for the requested size.
    WrittenStory Finish(StoryDraft draft);
}

public interface IStoryGenreCatalog
{
    IReadOnlyList<GenreDefinition> Genres { get; }
    IReadOnlyList<string> Interests { get; }
}
```

The caller loops `while (!draft.IsComplete)` and may save the draft after each step. That gives resume, progress and cancellation without a storage dependency.

`ReviewAsync` keeps each call (instruction and data) within 12,000 characters. A story that fits is one call. A longer one is split between paragraphs, which keep their numbers:

- each call says "part k of n";
- every part but the last is told not to report open threads or loose ends;
- later parts carry the summaries of the first event and of the one just before the part, each cut to 200 characters, and none still to come;
- a part that stays unreadable loses only its own findings; one `review_unavailable` finding is added.

Limit: the last part does not see threads opened in the parts between, so the human reviewer has to check those.

## 6. Models (records, immutable)

```csharp
public sealed record StoryRequest(
    string Language,          // "de" | "en"
    string AgeGroup,          // "preschool" | "class1-4" | "age11-14" | "age15-18"
    string GenreId,           // from the catalog
    int PageCount,            // allowed by BookSizes for the age group
    IReadOnlyList<string> InterestIds);   // 0..3, from the catalog

public sealed record GenreDefinition(string Id, IReadOnlyList<string> AgeGroups,
    IReadOnlyList<GenreBeat> Beats, string Guidance);
public sealed record GenreBeat(string Id, int Share, string Guidance);

public sealed record StoryOutline(
    string Title, string Premise, string Theme, int TargetWords,
    IReadOnlyList<Character> Characters, IReadOnlyList<Place> Places,
    IReadOnlyList<StoryObject> Objects, IReadOnlyList<StoryThread> Threads,
    IReadOnlyList<Fact> Facts, IReadOnlyList<StoryEvent> Events);

public sealed record Character(string Id, string Name, string Role, string Want,
    IReadOnlyList<string> FixedTraits, IReadOnlyList<string> KnowsAtStart);
public sealed record Place(string Id, string Name, IReadOnlyList<string> FixedFeatures);
public sealed record StoryObject(string Id, string Name, string? OwnerId, string? PlaceId); // exactly one of both
public sealed record StoryThread(string Id, string Question, bool MayStayOpen);
public sealed record Fact(string Id, string Text, bool IsTrue, bool IsClue);

public sealed record StoryEvent(
    string Id, string BeatId, string Summary, string PlaceId,
    IReadOnlyList<string> PresentIds, int Words, string Art,
    IReadOnlyList<KnowledgeUse> Learns,    // who learns which fact here
    IReadOnlyList<KnowledgeUse> Uses,      // who acts on which fact here
    IReadOnlyList<string> Shows,           // facts the reader sees here
    IReadOnlyList<string> UsedObjectIds,
    IReadOnlyList<ObjectChange> Changes,
    IReadOnlyList<string> Opens, IReadOnlyList<string> Closes);   // thread ids

public sealed record KnowledgeUse(string CharacterId, string FactId);
public sealed record ObjectChange(string ObjectId, string? OwnerId, string? PlaceId, bool Destroyed);

public sealed record StoryDraft(StoryRequest Request, StoryOutline Outline,
    IReadOnlyList<WrittenParagraph> Paragraphs, IReadOnlyList<StoryWarning> Warnings)
{ /* IsComplete: every paragraph slot is written */ }
public sealed record WrittenParagraph(string EventId, int Index, string Text);
public sealed record WrittenStory(string FileText, BookPlan Plan, IReadOnlyList<StoryWarning> Warnings);
public sealed record StoryWarning(StoryWarningCode Code, string? EventId, int? Paragraph);
public sealed record ReviewFinding(int Paragraph, string Problem);
```

Differences from the sketch in `story-structure.md` section 6: threads are opened and closed by events (no forward references), and `uses`, `shows` and `KnowsAtStart` are added so knowledge can be checked.

### Tracking

`KnowledgeState.Before(outline, eventIndex)` is a pure function: it replays all earlier events and returns, per character, the known facts; the facts the reader has seen; where every object is; and the open threads. It is never stored, so it cannot drift from the outline. **State comes from the outline, never from what the model says it wrote.**

Reader knowledge = `Shows` plus everything any character has learned.

## 7. Flow

### 7.1 Before any call
Validate the request: known language and age group, genre exists and fits the age, page count in `BookSizes.Allowed`, interests known. Else `ArgumentException`.

`TargetWords` = middle of the range in `story-structure.md` section 2, times 0.85 for German. Each beat gets `TargetWords × share / sum of shares`.

### 7.2 Outline
1. **Skeleton** call: title, premise, theme, characters, places, objects, threads. Input: age rules, themes and avoid list, genre guidance, interest ids, language.
2. **One call per beat**: the events of that beat and any new facts. Input: skeleton, state after the earlier beats (with the usable objects listed by place and by carrier; destroyed ones are left out), summaries of earlier events, the beat's guidance and word budget. The prompt states how many events to write and their lengths.

Code plans the threads; the model sends no `opens` or `closes`. The first beat gets every thread as `threadsToOpen` and code opens them in its first event. The last beat gets `threadsToClose` and code closes them in its last event. For `age15-18` the first thread with `MayStayOpen` is left open, but only if another thread is closed.

The reply schema limits every place, character and object reference to the declared ids. With no objects, `usedObjectIds` and `changes` must be empty.

One call per beat keeps each reply well under `num_predict` (8192), also for 64 pages. Ids of new facts and events are assigned by code if the reply repeats one.

### 7.3 Paragraph slots (code, no model)
Per event: `n = clamp(round(event.Words / middle paragraph length), 1, 3)`. One call writes one paragraph.
The word target of the next slot is the words still open in the event divided by the slots still open, kept inside the age band, so early long or short paragraphs are balanced out.

### 7.4 Paragraph call
`instruction`: fixed rules only (age rules, language, sentence limits, avoid list, write `{name}` literally, no other braces; German: no pronoun and no gendered noun for `{name}`, repeat `{name}` or restructure the sentence).
`data` (JSON): title, premise, theme; present characters with fixed traits; the place (and "move here from X" if it changed); what each present character knows now and learns in this event; objects in use; open threads; this event's summary; "paragraph i of n"; word target; one line for the next event; the last 2 paragraphs verbatim; one-line summaries of earlier events.

Facts that nobody present knows and this event does not reveal are **left out**, not listed as forbidden.

The instruction states the word target and the page limit.

A retry for a paragraph over the page limit asks to shorten it, keeping how it starts and how it ends. The rejected text is sent back as `tooLongParagraph` only if length was its sole fault and the request stays within 12,000 characters with it.

Reply schema: `{"paragraph": "..."}`. The model is not asked for new facts or changes (they could not be verified).

Older summaries are dropped oldest-first so that instruction plus data stay under about 12,000 characters. The tool currently runs with `num_ctx` 8192.

## 8. Validation

### 8.1 Skeleton and events (hard)

Each parsed skeleton and beat reply is first normalised by code (no model call). Only these slips are repaired; anything else stays a fault:

- A blank `ownerId` / `placeId` becomes null.
- A known place id in `ownerId` moves to `placeId`, and a known character id in `placeId` moves to `ownerId`, when the other field is empty.
- A declared object with a valid owner and a valid place keeps the owner.
- An object change with both keeps the side that differs from the object's state just before it (earlier changes of the same beat included). If both or neither differ, the fault stays.
- `{name}` in `Art` becomes "the hero" / "die Hauptfigur".
- Object ids are removed from `shows`.
- Event `Words` of the new beat are rescaled to its budget when a length or the sum is out of range and this number of events can meet it.

The rules after normalisation:

- JSON parses and matches the schema; required text is not empty; ids unique; all references exist.
- Exactly one hero; code sets the hero's name to `{name}`.
- At least one place; a skeleton without one is rejected at the skeleton stage (`no_places`).
- No braces anywhere except the literal `{name}`; none at all in `Art`.
- A learner, user or object user is present in that event.
- A used fact was known before the event or is learned in it.
- A used object lies at the event's place or belongs to a present character, and is not destroyed.
- A thread is opened before it is closed, and not closed twice.
- Beat word sum within 10 % of its budget; `Words` between the minimum paragraph length and 3 × the maximum.
- After the last beat: every thread that may not stay open is closed. `MayStayOpen` is only accepted for `age15-18`, once.
- Mystery-type rule, driven by `IsClue`: a clue used in a later event was shown in an earlier one.

### 8.2 Paragraph

| Check | Level |
|---|---|
| Parses, not empty, one line, no `[page]`, `[art:`, `---` or number heading | hard |
| Only `{name}` braces | hard |
| Words (`PageSplitter.CountWords`) within the page limit for age and language | hard |
| Longest sentence over the age limit | hard above 1.5 ×, else warning |
| Foreign script, or clearly the wrong language | hard |
| Same paragraph already written | hard |
| Outside the age paragraph band; mean sentence length; LIX for `de` younger groups | warning |
| German: pronoun or gendered noun in a sentence next to `{name}` | warning only; it may refer to another character |

Code cannot reliably find invented names or contradictions (German capitalises all nouns). The review call and the human reviewer cover that. A2 is therefore **not guaranteed by code**.

### 8.3 Finish
Throws if the draft is not complete. Renders `TITLE`, `TAGS` (genre and interest ids), `AGE`, `KIND: template`, `LANGUAGE`, `---`, then per event one `[art: …]` line and its paragraphs. The text must pass `StoryParser` and `Personaliser.Validate`. Then `BookPlanner.Plan(paragraphs, age, language, pageCount)`; a rejection (`TooShort`, `TooLong`) is a failure with that reason. The draft stays available.

## 9. Retry and errors

- Every model call has **at most 2 attempts** (skeleton, each beat, each paragraph, each review part). The second carries the concrete fault codes, for example `too_long: 52 words, limit 34`.
- A skeleton or beat retry also carries one hint per fault: the object, event or character, the field, and the allowed values or range. Hints contain no model-written free text. An id is repeated only if it is plain (1 to 24 of `A-Z a-z 0-9 _ -`), else it reads `(unnamed)`; allowed lists leave such ids out, and if none remain the hint says to use an id from that list. Hints go into the prompt only: `StoryAttempt.Reason`, the exception and the logs keep codes.
- Temperature: `StoryWriterOptions.CreativeTemperature` (default 0.7) for outline and paragraphs, on both attempts; 0 for review.
- Second failure: `StoryWritingException(reason, stage, eventId?, paragraphIndex?)`. It carries no story text or model output, like `TemplateProposalException`.
- An empty reply (unreadable or cut off) counts as a failed attempt.
- `HttpRequestException` and timeouts are not retried; they propagate. Cancellation propagates and is never counted as an attempt.
- A failed paragraph leaves the input draft unchanged, so the caller can call again.
- Review is best effort: after two unreadable replies for a call it adds one `review_unavailable` finding. The second attempt says the first was rejected (`unreadable_reply`).
- Logging: stage, attempt, reason code, duration. Never prompt, story or reply.

Cost: about 15 paragraph calls for a small preschool book, up to about 150 for 64 pages at `age15-18`.

## 10. Slices

One at a time, tests first (tester), then implementation (coding-agent).

| Slice | Content | Done when |
|---|---|---|
| 3a | Temperature seam | Ollama request carries the value; old callers unchanged |
| 3b | Outline records, `KnowledgeState`, `OutlineValidator` (no AI) | Rules of 8.1 tested |
| 3c | Request check, word budget, genre catalog, `CreateOutlineAsync` | Valid outline from a fake client |
| 3d | Slots, paragraph prompt and checks, `WriteNextParagraphAsync` | A draft can be completed with a fake client |
| 3e | `Finish` (render, book check) | Output parses, personalises and plans |
| 3f | `ReviewAsync`, DI, a `StoryTool write` command | Manual run on Ollama; compare models, read the German |

Section 13 describes the command. Resume needs the caller to serialise the draft; the command does that.

## 11. Test list

Fake `IAiClient` records instruction, data and temperature and returns scripted replies. Use neutral test text.

### 3a Infrastructure
1. `CompleteJsonAtAsync_Temperature_IsSentToOllama`
2. `CompleteJsonAsync_Default_SendsTemperatureZero`
3. `CompleteJsonAtAsync_TemperatureOutOfRange_ThrowsAndSendsNothing`
4. `CompleteJsonAtAsync_NonOverridingClientAtZero_UsesCompleteJsonAsync`
5. `CompleteJsonAtAsync_NonOverridingClientAboveZero_Throws`

### 3b Tracking and outline rules
6. `Before_FactLearnedEarlier_IsKnownOnlyToThatCharacter`
7. `Before_FactLearnedInLaterEvent_IsUnknown`
8. `Before_ObjectHandedOver_HasNewOwner`
9. `Before_ThreadOpenedNotClosed_IsOpen`
10. `Validate_ConsistentOutline_HasNoFaults`
11. `Validate_DuplicateIdOrUnknownReference_Faults`
12. `Validate_LearnerNotPresent_Faults`
13. `Validate_FactUsedBeforeLearned_Faults`
14. `Validate_ObjectElsewhereOrDestroyed_Faults`
15. `Validate_ThreadClosedBeforeOpenedOrTwice_Faults`
16. `Validate_ThreadLeftOpen_FaultsUnlessAllowedForOldestGroup`
17. `Validate_ClueUsedButNeverShown_Faults`
18. `Validate_BraceOtherThanName_Faults`
19. `Validate_EventWordsOutOfRange_Faults`

### 3c Outline
20. `CreateOutlineAsync_ValidReplies_MakesSkeletonThenOneCallPerBeat`
21. `CreateOutlineAsync_UnknownGenreOrPageCount_ThrowsWithoutCall`
22. `CreateOutlineAsync_GenreNotForAge_ThrowsWithoutCall`
23. `CreateOutlineAsync_ReplacedGenreCatalog_UsesItsBeats`
24. `CreateOutlineAsync_German_TargetIs85Percent`
25. `CreateOutlineAsync_HeroNameFromModel_IsReplacedByToken`
26. `CreateOutlineAsync_InvalidBeatOnce_RetriesWithFault`
27. `CreateOutlineAsync_InvalidTwice_ThrowsWithStage`
28. `CreateOutlineAsync_Calls_UseCreativeTemperature`
29. `CreateOutlineAsync_Cancelled_Propagates`
30. `CreateOutlineAsync_TransportError_PropagatesWithoutRetry`

### 3d Paragraphs
31. `WriteNextParagraphAsync_EventWords_GiveOneToThreeSlots`
32. `WriteNextParagraphAsync_Valid_AddsOneParagraphAndKeepsInput`
33. `WriteNextParagraphAsync_Prompt_OmitsUnknownFacts`
34. `WriteNextParagraphAsync_Prompt_HasPresentCharactersAndLastTwoParagraphs`
35. `WriteNextParagraphAsync_Prompt_ContainsOnlyTheNameToken`
36. `WriteNextParagraphAsync_German_InstructionForbidsPronounsForName`
37. `WriteNextParagraphAsync_LongStory_PromptStaysUnderLimit`
38. `WriteNextParagraphAsync_OverPageLimit_RetriesWithWordCount`
39. `WriteNextParagraphAsync_OtherBraceOrWordingToken_Retries`
40. `WriteNextParagraphAsync_MarkerOrLineBreak_Retries`
41. `WriteNextParagraphAsync_EmptyReplyTwice_ThrowsWithoutStoryText`
42. `WriteNextParagraphAsync_OutsideAgeBand_AddsWarning`
43. `WriteNextParagraphAsync_CompleteDraft_ThrowsWithoutCall`

### 3e Finish
44. `Finish_CompleteDraft_ParsesAsTemplateWithLanguage`
45. `Finish_Output_PersonalisesForAllWordings`
46. `Finish_Art_IsOneLinePerEventWithoutBraces`
47. `Finish_IncompleteDraft_Throws`
48. `Finish_BookRejected_ThrowsWithPlannerReason`

### 3f Review and wiring
49. `ReviewAsync_Findings_UsesTemperatureZeroAndKeepsText`
50. `ReviewAsync_UnreadableTwice_ReportsUnavailable`
51. `AddStoryWriter_WithAiClient_ResolvesStoryWriter`

## 12. Risks

- Story quality of a local model, especially German, is unproven. Judge it in 3f before building a page.
- Repeating `{name}` instead of pronouns may read stiffly (A2). Check in the same run.
- German genitive of names ending in s, x or z (`{name}s`) comes out wrong; the prompt should prefer "von {name}".
- Word targets may not fit the planner for short paragraphs; test 48 and the 3f run show how often.

## 13. 3f: `StoryTool write`

A manual run of the merged `StoryWriter` against local Ollama, to compare models and read the German. Nothing is published.

### Arguments

```
StoryTool write --lang de|en --age group --genre id --pages n [--interest id]... [--out folder]
StoryTool write --resume draft.json
```

Both forms also take `--provider` and `--model` (section 14).

- The first form needs all of `--lang`, `--age`, `--genre`, `--pages`. `--interest` may be given 0 to 3 times. No free text and no name argument.
- `--resume` takes no other option; the request comes from the file.
- Genre, interests and page count are checked by `StoryWriter` (7.1). Its `ArgumentException` is exit 2 with its message; no model call.
- An unknown genre or interest also prints the ids of `IStoryGenreCatalog`.

### Wiring

`StoryToolApp` gets one more optional factory, as for `translation`: `Func<WriteSetup?>? writing`, with `record WriteSetup(IStoryWriter Writer, IStoryGenreCatalog Genres, string OutputFolder, IReadOnlyList<string> Forbidden, TimeProvider Clock)`. `Program.cs` builds it with `AddAppLogging`, `AddAiClient(settings)` and `AddStoryWriter(settings)`.

Ollama settings are those of `translate`: `Ollama__BaseUrl` (local http only, enforced by `AddAiClient`), `Ollama__Model`, `Ollama__ContextSize` (default 8192 here too). The output header names the model.

### Output folder

- `--out`, else `StoryWriter__OutputPath`, else `story-drafts` beside the library (so outside the repository and outside `story-library`).
- A folder that is, or lies inside, the library or the variant folder is refused (exit 2). Compare full paths, ignoring case and a trailing separator, on whole segments (`story-library-x` is allowed).
- Files, with stem `yyyyMMdd-HHmmss-genre-age-lang` from the clock (add `-2`, `-3` if taken; never overwrite):

| File | Content | Written |
|---|---|---|
| `stem.draft.json` | `StoryDraft` (System.Text.Json) | after the outline and after every paragraph, via a temporary file and move |
| `stem.review.txt` | warnings and findings | after the review |
| `stem.txt` | `WrittenStory.FileText` | only when `Finish` succeeds |

`--resume` keeps the stem of the given file, which must be inside the output folder in force (`--out` is not allowed here; set `StoryWriter__OutputPath` for a custom folder). It may replace that stem's files. A missing or unreadable draft file is exit 1.

### Run and output

Outline, then `while (!draft.IsComplete)`, then `ReviewAsync`, then `Finish`. The console shows one progress line per step (`paragraph 12/40, 8 s`), never paragraph text.

The warnings and findings go to the console and to `stem.review.txt`:

```
WARNING LongSentence paragraph 4 (event e2)
REVIEW paragraph 7: <problem>
REVIEW story: <problem>
Book: 24 pages
```

- `StoryWarning.Paragraph` and `WrittenParagraph.Index` count from 0, `ReviewFinding.Paragraph` from 1 with 0 for the whole story. Print both from 1.
- A finding's text is model output: put it on one line, drop control characters, and replace `{name}` with the sample name.
- `review_unavailable` is printed like any finding and does not fail the command.
- The last line gives the three paths that exist.

### Exit codes

| Code | When |
|---|---|
| 0 | Story file written, with or without warnings and findings |
| 1 | `StoryWritingException` (print reason, stage, event, paragraph), including a `Finish` rejection such as `TooShort`; model unreachable or timeout; bad draft file; file write error; Ctrl+C |
| 2 | Wrong arguments, request refused, forbidden output folder, not set up |

After exit 1, print `Resume: StoryTool write --resume <path>` if a draft file exists. A failed outline leaves no file.

### Logging (section 9)

`Application` has no logger and gets no package. Cheap enough: one optional callback on the options, which the tool prints to stderr.

```csharp
public Action<StoryAttempt>? AttemptFinished { get; init; }   // on StoryWriterOptions
public sealed record StoryAttempt(string Stage, int Attempt, string? Reason, TimeSpan Duration);
```

It is called once per model reply in the three attempt loops (skeleton and beat, paragraph, review). `Reason` is the fault codes, or null when accepted. No prompt, story or reply. A transport error or cancellation reports no attempt. The tool registers its `StoryWriterOptions` as a singleton; line format: `attempt beat 2: too_long (14.2 s)`.

### Tests

Application (`StoryWriter` with the fake client):

1. `AttemptFinished_RejectedThenAccepted_ReportsBothWithStageAndReason`
2. `AttemptFinished_ParagraphAndReview_ReportStage`
3. `AttemptFinished_TransportError_ReportsNothing`

`StoryTool.Tests` (`WriteCommandTests`, fake `IStoryWriter`, temporary folders):

4. `Write_ValidRequest_WritesDraftReviewAndStoryAndExitsZero`
5. `Write_MissingOrRepeatedOption_ExitsTwoWithoutWriting`
6. `Write_Interests_ArePassedInTheRequest`
7. `Write_RequestRefused_ExitsTwoWithMessage`
8. `Write_OutputInsideLibraryOrVariants_ExitsTwo`
9. `Write_SiblingWithSamePrefix_IsAllowed`
10. `Write_ExistingStem_DoesNotOverwrite`
11. `Write_WarningsAndFindings_ArePrintedAndSavedCountingFromOne`
12. `Write_Finding_IsOneLineWithoutNameToken`
13. `Write_ParagraphFails_KeepsDraftPrintsResumeAndExitsOne`
14. `Write_FinishRejected_KeepsDraftAndReviewWithoutStoryFile`
15. `Write_ModelUnreachable_ExitsOne`
16. `Write_Resume_ContinuesAtNextParagraphWithoutNewOutline`
17. `Write_ResumeBadOrOutsideFile_ExitsOne`
18. `Write_Output_ContainsNoParagraphText`

Manual run: one German and one English story per model; read the German for A2 and the genitive risk (section 12).

## 14. Writing with Claude (#90)

The local model stays the default. `write` uses the paid Anthropic API only when asked:

```
StoryTool write ... --provider claude --model claude-sonnet-5-6
StoryTool write --resume draft.json --provider claude --model claude-sonnet-5-6
```

- `--model` is required with `--provider claude`, must be an API model id (`claude-...`; aliases such as `sonnet` are refused) and is not allowed otherwise. `--resume` does not remember the provider: the resume line repeats both options.
- Only `write` is affected. `translate`, template proposals and the web app stay as they were.
- No subscription sign-in or CLI is used: a consumer subscription is not meant for commercial use, and the stories are for sale (decision on #90).

### Key

`ANTHROPIC_API_KEY`, or `Anthropic:ApiKey` from user secrets (`dotnet user-secrets set Anthropic:ApiKey <key> --project tools/StoryTool`) or `Anthropic__ApiKey`. A missing key is exit 2, before any request. The key is sent only in the `x-api-key` header and is never logged, saved or printed.

### Request

`AnthropicAiClient` implements `IAiClient`. Fixed address `https://api.anthropic.com/v1/messages`, no redirects, `anthropic-version: 2026-10-21`. The instruction is the system prompt and the data is the one user message; as with the local model, only the literal `{name}` stands for the child. `max_tokens` is 16000 (thinking counts towards it). The timeout is 10 minutes. The outbound log records method, host, path, status and duration only.

- **Temperature.** Sonnet 5.6 answers 400 to `temperature`, so none is sent. The client sets `IAiClient.AcceptsTemperature` to false and `StoryWriter` then asks for 0 in every stage. `CreativeTemperature` has no effect on Claude.
- **Schema.** Strict output takes a subset of JSON Schema. The client adds `additionalProperties: false`, removes `maxItems`, `minItems` above 1 and numeric limits, and writes a nullable enum as `anyOf`. An array limited to 0 items gets that as its description. The code validation of the reply is unchanged and still applies.

### Errors

Every error ends the run with exit 1 and keeps the draft.

| Case | Behaviour |
|---|---|
| 429 or 529 | Waits `retry-after` (without it 2 s, then 4 s), at most 2 retries |
| `retry-after` over 60 s, `x-should-retry: false`, spend limit | No retry |
| 401, 403 | Key refused |
| 402, 429 after retries | Usage or billing limit |
| `stop_reason` other than `end_turn` (`max_tokens`, `refusal`, ...) | Failed, not retried |
| Other status | Failed with the status and the API's message |

The writer's own single retry of a rejected reply (section 9) still applies and is paid for.

Sources, read 2027-01-02: platform.claude.com pages on structured outputs (schema rules), API errors, the 2026-10-21 version and the Sonnet 5.6 migration guide. No real request has been made, so neither the request shape nor the story quality is confirmed against the live API.

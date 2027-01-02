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
2. **One call per beat**: the events of that beat and any new facts. Input: skeleton, state after the earlier beats, summaries of earlier events, the beat's guidance and word budget. The last beat is told which threads are still open.

One call per beat keeps each reply well under `num_predict` (8192), also for 64 pages. Ids of new facts and events are assigned by code if the reply repeats one.

### 7.3 Paragraph slots (code, no model)
Per event: `n = clamp(round(event.Words / middle paragraph length), 1, 3)`. One call writes one paragraph.
The word target of the next slot is the words still open in the event divided by the slots still open, kept inside the age band, so early long or short paragraphs are balanced out.

### 7.4 Paragraph call
`instruction`: fixed rules only (age rules, language, sentence limits, avoid list, write `{name}` literally, no other braces; German: no pronoun and no gendered noun for `{name}`, repeat `{name}` or restructure the sentence).
`data` (JSON): title, premise, theme; present characters with fixed traits; the place (and "move here from X" if it changed); what each present character knows now and learns in this event; objects in use; open threads; this event's summary; "paragraph i of n"; word target; one line for the next event; the last 2 paragraphs verbatim; one-line summaries of earlier events.

Facts that nobody present knows and this event does not reveal are **left out**, not listed as forbidden.

Reply schema: `{"paragraph": "..."}`. The model is not asked for new facts or changes (they could not be verified).

Older summaries are dropped oldest-first so that instruction plus data stay under about 12,000 characters. The tool currently runs with `num_ctx` 8192.

## 8. Validation

### 8.1 Skeleton and events (hard)
- JSON parses and matches the schema; required text is not empty; ids unique; all references exist.
- Exactly one hero; code sets the hero's name to `{name}`.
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

3f needs its own short design note for the command's arguments and output folder. Resume needs the caller to serialise the draft; the command does that.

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

# Store version 2 design

Date 2027-01-01. Based on `feat/issue-5-m1` (1bfc575). Design only. Keeps `logging-design.md` and `story-pipeline.md` unless section 0 says otherwise.

## 0. Rules kept and changed
- Kept: names never logged (any mode), never in URLs, prompts, file names, cache keys, PDF metadata or exception text; `ILogService<T>`; Application has no package references; **draft gate** (unapproved content is served only in Development, by folder and now also by status).
- **Changed, needs owner approval (Q1):** `story-pipeline.md` section 4 says the name is never stored. A saved child profile stores it encrypted, with consent. Guest personalising stays as today. Update that section in slice S6.
- Also never log: emails, user or child ids, search text, story text submitted by users, consent content.

## 1. German first, English switchable
- `IStringLocalizer` with `.resx`, one pair per area to avoid merge conflicts: `Web/Resources/{Shared,Account,Family,Catalog,Product,Submit,Admin}.resx` (**neutral = German**) and `.en.resx`. PDF and e-mail texts: `Infrastructure/Resources/{Book,Mail}.resx` + `.en.resx`.
- Culture: default `de-DE`; only a cookie (`.AspNetCore.Culture`, value is the culture only, SameSite=Lax) switches it. `POST /culture` with antiforgery and a local-only return URL. No `Accept-Language`, route or query provider. A signed-in preference is copied to the cookie at login.
- Application returns **codes** (`ValidationError(Code, Field, Args)`, `StoryFormatReason`); Web translates. Never show `ex.Message`.
- Also localise: model-binding messages, DataAnnotations, Identity (`IdentityErrorDescriber` subclass), client-side validation, HTMX failure notices, error/404/429 pages, `alt`/`aria-label`/`title`, page titles, age and tag labels, dates and numbers, the Identity UI (own Razor pages; do not use the packaged English UI).
- **Book language** (`de`/`en`) is a property of the story edition and drives PDF texts, independent of the UI language. Story titles and summaries are content (catalog files), not resx.
- Guards (tests): identical key sets in de/en; no empty value; same `{0}` placeholders; a Razor scan finds no literal visible text.

## 2. Accounts, children, data protection
**Database.** SQL Server provider for the running app everywhere: Floci SQL emulator locally, Azure SQL in production. **SQLite only in tests** (`EnsureCreated`). One migration set (SQL Server); a separate opt-in test applies it to the emulator. Use a **new database** (`aibookstore`): the seeded `pocdb.Stories` table (int keys) does not match. The emulator port is random: keep the connection string in user-secrets and add a refresh script in `D:\_Code\Tools`. Azure: managed identity, no `sa`. Without a connection string the file catalog still works and account pages are off. Both DbContext registrations keep the outbound interceptor; never `EnableSensitiveDataLogging`.

**Identity.** ASP.NET Core Identity, Guid keys, confirmed e-mail required, lockout, optional TOTP (required for Editor/Admin), `Secure` HttpOnly cookies. Roles: Parent, Editor, Admin. Accounts are for adults (self-declared). No name, child data or e-mail in claims beyond what Identity needs.

| Entity | Fields (minimum) |
|---|---|
| `ShopperProfile` | UserId, UiCulture, DisplayName? (encrypted). No address or phone until checkout exists |
| `ChildProfile` | Id, OwnerId, Nickname (encrypted), AgeGroup, Wording. **No** birthday, surname, photo, school. Max 6 |
| `ConsentRecord` | UserId, Purpose, NoticeVersion, GivenAtUtc, WithdrawnAtUtc? |
| `SavedBook` | Id, OwnerId, StoryId, StoryVersion, options (closed values), PageCount, ChildId?. No rendered text, no PDF |

- **Consent:** separate unticked box per purpose, declaration of parental responsibility, shown before the first child is saved. Withdrawing deletes the child profiles. Proposed legal basis: GDPR Art. 6(1)(a) for child profiles, 6(1)(b) for the account; a lawyer must confirm this, the notice, processor agreements and the record of processing.
- **Deletion:** child or whole account, immediate hard delete with cascade (profiles, saved books, submissions, blobs), after password re-entry. Backups expire by Azure SQL retention; a deletion ledger (ids and date only) is re-applied after any restore. Unconfirmed accounts are purged after 7 days; inactive accounts: Q5.
- **Export:** authenticated POST returns JSON (account, children, consents, saved books, submissions), `no-store`, not kept on the server.
- **Encryption:** TLS, TDE, plus field encryption of nickname, display name and submitted text via `ISensitiveDataProtector` (ASP.NET Data Protection, purpose per field). Key ring persisted (Azure: Blob, wrapped by Key Vault; local: user profile), backed up and **never purged**: losing it loses the data. Encrypted fields cannot be searched; none needs to be.
- Every query filters by `OwnerId`; another user's id returns 404. Child and book ids travel in POST bodies, never in URLs.

## 3. Catalog, product page, options
> Updated by `order-design.md`: book size (section 2, not a free option), picture count (3.1), titles per shop language (5).

- `content/catalog/<storyKey>.json` (in git): storyKey (opaque slug), version, status (`Draft|Approved`), language, translationOf?, title, summary, tags, ageGroup, template flag, allowed options, page sizes, provenance (section 5). Missing or invalid metadata, or `Draft`, is not served outside Development.
- **Controlled tags** (labels in resx): animals, nature, adventure, friendship, bedtime, family, fantasy, fairy-tale, humour, rhyme, seasons. Current library tags are only age + `public-domain`, so tagging is real editorial work.
- `GET /stories/{storyKey}`: cover, summary, reading age, length, language editions, sample pages (neutral), options; `POST` previews. Name only in the POST body, `no-store`.
- `OptionPolicy(tags, ageGroup, template)` is a pure function over `content/catalog/options.json`; the server rejects anything not offered.

| Option | Offered when |
|---|---|
| Name, wording | template only |
| Page count 32/64 | sizes that fit (section 7) |
| Cover colour theme (Forest, Space, Ocean, Castle, Meadow) | always; never preselected by gender |
| Companion animal / favourite colour | tag animals or adventure, **and** the template declares the token |
| Dedication | preset sentences only (Q6) |
| Large print | preschool, class1-4 |

Template tokens gain `{opt:companion}`: closed values only, with each language's grammatical forms authored in a lexicon. No free text except the name.

## 4. Look, navigation, search, filters
- Keep the cream/teal/marigold palette and system fonts; add large illustrated cover cards, rounded age and theme tiles, friendly empty states. WCAG AA, 44 px targets, focus rings, reduced motion, mobile first. Vendor HTMX locally; pages work without JavaScript.
- Header: Stories, Themes, My books, Family, Write a story, language switch. Breadcrumbs on product pages.
- `IStorySearch` (Application, pure): in-memory index built from catalog files, no database full-text (SQLite and SQL Server differ). Searches title, summary, tag labels and body in **both** languages; results show which editions exist.
- Folding: lowercase, strip accents, `ß`=`ss`, `ä`=`ae`=`a` (same for ö, ü); prefix and substring match (German compounds: "Maus" finds "Feldmaus"). Rank title > tags > summary > body.
- Filters: age, tags, book language, page size, personalisable; sort by title or length. Closed-value filters use GET. **Free-text search is a POST** (a parent may type the child's name; keep it out of history and server logs).

## 5. Finding more public-domain stories
- German is the main language but the library (334 files) is English only: German source texts are the first need.
- Rule of thumb for Germany: free when author **and translator and illustrator** died over 70 years ago, counted to year end (on 2027-01-01: died 1956 or earlier). Other sales countries differ. A new edition, retelling or translation has its own rights.
- Candidates with named protagonists, each still to be checked per edition: Hänsel und Gretel (Grimm), Heidi (Spyri), Peterchens Mondfahrt (Bassewitz), Alice (Carroll), Pinocchio (Collodi), Peter Rabbit (Potter), Nils Holgersson (Lagerlöf). Trademarks and film-related character designs need a separate check. "Old-looking" is not enough (e.g. Die Häschenschule: author died 1960, not free yet).
- Sources: German Wikisource, Project Gutenberg, Internet Archive scans. Respect each site's terms; manual download or documented API, no scraping. Strip Gutenberg branding from books.
- `StoryTool import <file> --meta <json>`: clean, language, word count, likely protagonist and tag suggestions, duplicate check; writes `Draft` only.
- **Publish needs** provenance: source URL, retrieval date, author and translator with death years, edition, evidence, reviewer. Editor also checks age fit and dated or cruel content (#34). Preschool labels are wrong today (all 16 are too long even for 64 pages).

## 6. Story to name-template service
> Updated by `order-design.md` section 6: one `{name}` token; `{name:gen}` below is dropped.

`ITemplateProposalService.ProposeAsync(storyKey, protagonist, ct)` uses `IAiClient` (new; `CompleteJsonAsync(instruction, data, schema, ct)`, Ollama implementation over `HttpClient`, local URL only, prompt and body never logged).
1. The model returns a list of **edits** only, never rewritten text and never character offsets (local models cannot count them). Exactly two shapes; any other field or type refuses the whole answer:
   ```json
   {"edits":[
     {"original":"Hans","token":"{name}","occurrences":"all"},
     {"original":"he","token":"{he|she|they}","context":"then he ran home"},
     {"original":"he","token":"{he|she|they}","context":"he said he could","occurrence":2}
   ]}
   ```
   - Name: `original` is the protagonist, `occurrences` is always `"all"`.
   - Gendered word: `context` (1 to 200 characters) is an exact, case-sensitive fragment that stands **once** in the story lines. It may run across **one** line break (LF or CRLF, read as a space), never across a blank or whitespace-only line, an art line or a number heading. `original` itself must stand on one line. `occurrence` (from 1) counts the whole-word matches of `original` **inside the context**, not in the story. It is needed only when there is more than one.
   - At most 200 edits.
2. Code finds the positions. Whole words only, judged against the story text, not the cut edges of the context. Art lines (`[art:`) and number headings (a line that is only `12`, `12.` or `12)`; `12.` or `12)` followed by a title without `.!?`; `CHAPTER` plus a number) are invisible to both shapes: never counted, matched or replaced. Every byte outside the named spans, line breaks included, is copied unchanged.
   - **One bad edit is skipped, the good ones are applied.** Reasons: context missing (`ContextNotFound`) or standing twice (`AmbiguousContext`), word not in it (`OriginalNotInContext`), `occurrence` missing (`AmbiguousOccurrence`) or wrong (`OccurrenceMismatch`), span already taken (`OverlappingSpans`), `BadToken`, `NotReplaceable`. Name edits are placed first, then wording edits in the model's order; a skipped edit takes no span.
   - **The whole answer is still refused, and nothing is written,** if it is not valid JSON in the shapes above, exceeds a limit (200 edits, 200 context characters), or no name edit succeeds (`NoNameReplaced`).
   - Skipped edits are listed with their reason, in the model's order, for the editor: `Skipped` in the result (`Edits` holds only the applied ones) and `<storyKey>.skipped.json` in `templates-draft`, `{"skipped":[{"original","token","context","occurrence","reason"}]}`. With nothing skipped there is no such file, and a stale one is removed. An existing draft keeps its draft and list. The list quotes story and model text: it is never logged, never served and never a story.
3. Validator (on the draft, after skipping): token syntax; remaining protagonist names and aliases; remaining gendered words (flag list per language); renders boy, girl, neutral with a short, a long and an s-ending name.
4. Editor reviews side by side, edits, approves each span and then the whole. Output is `Draft` in `templates-draft`; **no code path publishes** without an Editor action recorded with who and when.

Header gains `LANG: de|en`; new token `{name:gen}` (German: "Lenas", but "Max’"; English: "Lena's").

**Risks (expect heavy manual work):**
- German agreement: er/sie, sein/ihr plus the noun's gender and case (`seinen Hund`/`ihre Katze`), relative pronouns, adjective endings, Junge/Mädchen, Prinz/Prinzessin, Bruder/Schwester. Whole phrases go inside the three options; never auto-inflect.
- German has no settled singular "they": the neutral variant must be reworded (usually repeating the name) and authored by a person.
- Neuter heroines (`das Mädchen … es`, Rotkäppchen), diminutives, nicknames, rhymes and verse (Max und Moritz) often cannot be templated: reject.
- English neutral "they" changes verb agreement.
- The model misses mentions, mistakes another "er" for the hero, or misquotes the context. Death or violence reads far worse with one's own child: content check before templating.

## 7. Every book is exactly 32 or 64 pages
> Updated by `order-design.md` section 2: the story's length decides the size; only custom stories let the customer choose.

**Definition (Q4):** N = interior PDF pages. The cover is a separate 2-page file (front, back). Interior: page 1 title, page 2 dedication (classics: "This book belongs to" line), pages 3 to N-1 content, page N imprint (rights, source, AI-illustration notice). Content slots **S = N-3 = 29 or 61**. The minimum is 32 because printed books are hardcover (#83).

A story too short for 32 pages has no print size. It keeps a screen-only page-turn preview that cannot be printed or ordered (#83, `book-preview-design.md` D4a).

| Age | Words per text page (en) | Allowed N | Layout |
|---|---|---|---|
| preschool | ≤40 | 32 | picture on each page |
| class1-4 | ≤90 | 32, 64 | picture on each page |
| age11-14 | ≤200 | 32, 64 | pictures at least every 2nd page |
| age15-18 | ≤300 | 32, 64 | pictures at scene starts |

German limits start 15% lower and are tuned by render tests. `BookPlanner.Plan(paragraphs, age, language, N)` is pure and returns a page list or a reason:
- **Fits:** text pages T ≤ S. Fill S-T with full-page art pages, spread evenly, at most S/3 of the book.
- **Too short** (cannot reach two thirds of S with text pages plus art): try the smaller N; otherwise reject. No blank or repeated pages.
- **Too long for 64:** (a) split into volumes at chapter or `[page]` boundaries, each meeting these rules; or (b) an AI-assisted **condensed edition**, a new Draft version approved by an Editor and labelled "shortened"; or (c) reject. Never shrink type, cut silently or condense at order time.
- Planning uses the longest token option and a 30-character name. The renderer uses fixed pages (no flow); a final check counts PDF pages and fails unless equal to N. This replaces the 60-page refusal and the overflow rule in `story-pipeline.md`.
- Publishing requires a successful plan and test render for every offered size, wording and language. Library measured with `StoryTool check` (#83): stories that fit a size are class1-4 124 of 200 (72 too short, 4 too long), age11-14 0 of 101 (99 too short, 2 too long), age15-18 3 of 17 (14 too short), preschool 0 of 16 (all too long). Whether stories without a print size keep an on-screen preview is not decided.

## 8. User-submitted stories
- Signed-in, confirmed e-mail. Plain text only (no HTML, links or uploads), title + body ≤6,000 words, encrypted. **Private by default**; only the owner can read, print or delete it.
- Rights declaration (versioned, timestamped): own work, no third-party text or characters, no real persons' data without permission. Publishing needs a second, explicit grant of use (terms: Q7).
- States: `Private → Submitted → Approved | Rejected`, `Withdrawn`. Any edit returns to Private. Approval is by an Editor only, never by a model. Public copies carry no account data or child names.
- Abuse: rate and size limits, blocklist plus local-model screening (advisory), report button, Editor takedown with reason to the author, account suspension. Legal notice-and-action duties: lawyer.
- **Prompt injection:** story text is data, sent apart from instructions and delimited; the model has no tools, database or network access; output must match a schema with closed values; its verdict can only raise a flag. Output is HTML-encoded.
- **Images:** free text may contain names, so image prompts for user stories are built from closed scene choices (place, animal, time of day), never from the text. No "the text is already anonymous" assumption. Sending submissions to a cloud model later needs a new decision and consent.

## 9. Illustrations and PDF
- `ComfyUiImageGenerator : IImageGenerator`, FLUX.2 klein 4B (Apache 2.0), `AddHttpClient`, `ComfyUI:BaseUrl`, fixed workflow JSON in repo, poll for completion, timeout, cancellation. Placeholder stays default and for tests. ComfyUI was not reachable on port 8188 today.
- Art notes stay English, closed-option values only, never a name. Approved character sheet as reference per story; seed and workflow version stored.
- Generate **ahead of time**, not in a web request: a job per (storyKey, version, page, wording, options), stored in Blob, Editor reviews each image before approval. Keys contain no name, so images are shared across customers. Customer requests only render the PDF, synchronously (no name in a job queue). User stories use a job with progress.
- Aim for 300 DPI (upscaling step; print size Q4). Add an AI-generated-image notice.
- **QuestPDF Community licence** is free only for individuals and businesses under USD 1,000,000 annual gross revenue (also charities, academic, open source); public-sector and publicly traded companies are not eligible; 90 days to buy after crossing. Setting `LicenseType.Community` declares we qualify. Recheck for the pinned version.

## 10. Implementation slices
Test-first. A/I/W/S = Application, Infrastructure, Web, StoryTool tests. Each slice adds its own `AddX()` extension, resx pair and test files. Only one slice at a time edits `Program.cs`, `_Layout.cshtml`, `_Styles.cshtml`, csproj/sln. No slice renders a literal string after S1.

**S1 Localisation** (first; alone). Resx, culture cookie, existing views converted.
1. (W) German without a cookie, even with `Accept-Language: en`. 2. (W) `POST /culture` switches; antiforgery; external return URL refused. 3. (W) Validation and 404 texts in both. 4. (W) Key/placeholder parity. 5. (W) No literal text in views.

**S2 Catalog metadata and search** (after S1).
6. (A) Metadata validation; no provenance means not approvable. 7. (I) Draft hidden outside Development. 8. (A) Umlaut, ß, compound and both-language search. 9. (A) Filters combine; ranking order. 10. (W) Search text never in URL or logs.

**S3 Page planner** (parallel with S2; only `Application/Books/`).
11. (A) Every success yields exactly N with title, dedication, imprint. 12. (A) Art filling limit; too short gives a reason. 13. (A) Too long gives volumes or a reason; no words lost. 14. (A) German limits; 30-character name fits. 15. (A) Age/size matrix.

**S4 Templates v2** (parallel with S2, S3; only `Application/Stories/`, parser tests).
16. (A) `LANG`, `{name:gen}`, `{opt:*}`. 17. (A) s/ß/x/z genitive. 18. (A) Unknown option or value rejected. 19. (A) Art notes stay name-free.

**S5 Identity and database** (after S1; parallel with S2 to S4; owns `Program.cs` this round).
20. (I) Model builds on SQLite; migration applies to emulator (opt-in). 21. (W) Register, confirm, login, lockout in both languages. 22. (W) Editor pages refused to Parent. 23. (I) Catalog works without a connection string; no e-mail in logs.

**S6 Children and GDPR** (after S5, Q1).
24. (I) Nickname ciphertext in the database, round trip. 25. (W) No save without consent. 26. (W) Other user's child gives 404. 27. (I) Delete and withdrawal cascade; ledger has ids only. 28. (W) Export complete, `no-store`. 29. (W) Debug mode: no name in any log.

**S7 Store look and product page** (after S2, S3, S4; saved children after S6).
30. (A) Option policy by tags and age. 31. (W) Forged option refused. 32. (W) Both editions and length shown. 33. (W) Name only by POST, `no-store`. 34. (W) Works without JavaScript; labelled controls.

**S8 PDF** (after S3, S4; parallel with S7: Infrastructure only).
35. (I) Exactly N pages for 32/64 and cover of 2. 36. (I) Worst-case text does not overflow. 37. (I) German glyphs; no name in metadata. 38. (S) No partial file, no name logged.

**S9 ComfyUI and image store** (after S8 contracts; parallel with S10).
39. (I) Fake HTTP: submit, poll, fetch, timeout, cancel. 40. (I) Logs lack prompt and body. 41. (A) Cache key has no name. 42. (W) Unapproved images not served outside Development.

**S10 AI client, templating, import** (after S4; StoryTool and `Infrastructure/Ai/`).
43. (I) Ollama client: schema, timeout, retry, no prompt in logs. 44. (A) Spans change nothing else; bad offset rejected. 45. (A) Leftover name or pronoun flagged. 46. (A) Result is always Draft. 47. (S) Import without provenance stays Draft. 48. (A) Condensed edition is Draft and labelled.

**S11 User stories** (after S5, S6, S10, S8; last).
49. (W) Private by default, owner only. 50. (W) Declaration required; limits enforced. 51. (A) Injection fixtures cannot approve or change state. 52. (A) Edit revokes approval. 53. (A) Image prompt contains no story text. 54. (I) Account deletion removes submissions and images.

Parallel rounds: **S1** → **S2, S3, S4, S5** → **S6, S8, S10** → **S7, S9** → **S11**.

## 11. Open questions for the owner
1. May a child's nickname be stored (encrypted, with consent)? If not, S6 stores only age group and wording.
2. Do we qualify for QuestPDF Community? Who is the legal operator, and who reviews GDPR, terms and imprint?
3. Who acts as Editor (images, templates, translations, moderation), in German? This limits how fast the catalog grows.
4. Is "N = interior pages, separate cover" right? Print shop (which, trim size, bleed) or home printing only?
5. Retention for inactive accounts (proposal: 24 months with warning) and minimum user age (proposal: 18)?
6. Is a free-text dedication wanted? Default: preset only.
7. May user stories be published at all in this version, and may they ever be sold? Proposal: private only first.
8. Should search engines index English pages? Cookie-only language means they see German; `/en/` URLs would fix that and hold nothing personal.
9. How many German stories at launch, and may we commission translations or retellings?
10. Selling countries (affects public-domain status), and should payment/checkout be in this version? It is not designed here.

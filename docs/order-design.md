# Orders with picture uploads (#56, #57, #52)

Date 2027-01-01, branch `feat/issue-45-store-v2`. Design only. `store-v2-design.md` (sv2) and `logging-design.md` apply; where they differ on book size, name tokens, titles or orders, this document wins. The owner approved the defaults of the first version and added the rules in sections 2 to 6.

**Owner requirements:** an order handles picture uploads; the story's length decides the book size, except for a custom story; photos are kept safe; an order stores everything needed to produce it; each story stores its picture count and an approved title per shop language; a template's child name is exchanged by plain search and replace.

## 0. Changes to earlier rules (approved)
- sv2 `ChildProfile` has no photo. It stays so: pictures belong to **one order**, never to a child profile.
- sv2 section 8 ("no uploads") still holds for submitted stories.
- An order **snapshots the child's name and wording** (encrypted), so it can be produced later. This extends the change in sv2 section 0.
- No real payment and no shipping: no address, phone or card data. "Place order" orders a PDF.

## 1. Order flow (signed-in, confirmed parent)
Accounts off (no connection string) means orders are off. Every step is a server page that works without JavaScript; each POST has antiforgery, `no-store`, ids and names in the body only.
1. **Story:** approved library story (draft in Development only), or the parent's own **custom story** (sv2 section 8). Records source, story key, version, book language.
2. **Personalise:** saved child or typed name, wording, cover theme, preset dedication (`BookOptions`). A custom story is printed as written: no name or wording step.
3. **Size:** library story: shown, not chosen. Custom story: the parent chooses (section 2).
4. **Pictures** (optional): consent, upload, remove, choose slot.
5. **Preview:** rendered pages with pictures and print warnings. Personalised HTML is never stored or cached.
6. **Place order:** summary, "no payment is taken", confirm. The server revalidates story, size, options, pictures and consent, builds the snapshot (section 4) and fixes the order. If it differs from what was previewed (hash in a hidden field), Place is refused: "please check the preview again". A repeated POST changes nothing.

The wizard is one `Draft` order in the database, so no name sits in session or cookie. The current order travels in a hidden field. `My orders` lists orders by date and title.

## 2. Book size
Sizes are 32 or 64 interior pages (sv2 section 7). Printed books are hardcover with at least 32 pages (owner decision, #83). The order flow takes sizes from `BookSizes` only and must refuse a document with `BookDocument.ScreenOnly` (the screen preview of a story too short to print); it never calls `ScreenPreview`.

**Library story: automatic.** The size is the **smallest size the planner accepts** for that story version and language (`BookSizes.Fitting(...)` first entry; age limits of sv2 section 7 apply). It is computed from the template text, never from the personalised text, so every child gets the same size. German may come out larger than English. It is stored as `bookSize` in the edition's metadata and in the snapshot. No control to change it; a posted size is ignored, and no editor override exists. If no size fits, the edition cannot be published or ordered (sv2 section 7: volumes or a condensed edition as a new version).

**Custom story: free choice of 32 or 64.** The age group the parent picks only sets the words per page; it does not remove a size. "Free" cannot mean that any text fits any size. Each size that does not fit is shown disabled with its reason, and the server refuses it:

| Case | What the parent sees | Way out |
|---|---|---|
| Too long for this size | "Does not fit in N pages" | choose a larger size or shorten the text |
| Too long for 64 | "Too long for one book" | shorten or split the story |
| Too short for this size | "Too short for N pages" | choose a smaller size or write more |
| Fits no size (e.g. under 40 words) | not orderable | write more |

Text is never cut, shrunk, condensed, repeated or padded with blank pages. Changing the text re-runs the check. A story the planner accepts only at 32 offers only 32.

## 3. Pictures of a story, and parents' photos

### 3.1 Story picture count
`pictureCount` is stored per edition (story key, version, language) in the catalog metadata. It counts the **story illustrations** the edition needs.

`PictureCount.For(plan, ageGroup)` is pure, over the page plan at `bookSize`:
- 1 for the title page (also used on the cover front);
- 1 for every `Picture` page;
- text pages: preschool and class1-4 all; age11-14 the 1st, 3rd, 5th and so on; age15-18 the first text page and each one that starts a scene (`[page]` or chapter heading).

Dedication ornament, imprint, cover back and parents' photos are not counted. `BookPlan` pages gain `HasPicture`, so count, image jobs and renderer use one answer (the planner must keep scene starts).

**Override:** an Editor may set `pictureCountOverride` with a reason; who and when are recorded. Range: minimum 1 + number of `Picture` pages (none may be left empty); maximum 1 + picture pages + text pages. The remaining pictures are spread evenly over the text pages. Outside the range, publishing is refused. Effective count = override, else computed. A new version or size recomputes and drops the override. Publishing needs that many approved images. For a custom story it is computed when ordering (no override) and stored only in the snapshot.

### 3.2 What an uploaded photo is for
| | A: photo printed in the book | B: reference for the local image model |
|---|---|---|
| Result | the real photo on a chosen page | drawn character that resembles the child |
| Child data | stored, printed | also processed by a model; likeness kept in generated images |
| Risk | low, predictable | likeness quality unproven; wrong or unsettling images; biometric question for the lawyer |
| Effort | upload + PDF | ComfyUI job per order, GPU queue, human review, deletion of all derived files |

**A only in this version.** One photo in a "This book belongs to" frame on page 2, plus up to 3 on `Picture` pages (instead of that page's illustration, never instead of text; a book without `Picture` pages has only page 2). B is a later, separate decision after a test with adult or synthetic faces. Store `Purpose` per picture so B needs no rework; B consent never follows from A consent. Under A **no upload reaches any model** (no `IAiClient`, no `IImageGenerator`).

**Consent** (unticked box, shown before the first upload, `ConsentRecord` purpose `order-photo`, versioned, de and en). The notice must say:
- who the controller is; the pictures are used only to make this book; stored encrypted on our systems; not used for training, advertising or AI; not shared with others;
- when they are deleted (section 7), how to withdraw, and that a downloaded or printed PDF is outside our reach;
- the declaration: "I have parental responsibility for the children shown, or their parents' permission; anyone else shown agrees; I may use this picture."
- Ask for no nude or bathing pictures and no documents, school names or house numbers in view.

Draft legal basis GDPR Art. 6(1)(a), parental consent; a lawyer confirms text and basis (Art. 8, 9, DPIA).

### 3.3 Keeping photos safe
**Limits:** JPEG or PNG only; 10 MB per file; at most 4 pictures and 40 MB per order; width and height each ≤ 8,000 px and ≤ 40 megapixels. HEIC, GIF, WebP, SVG, PDF: refused with a plain message. Kestrel and form limits set on this endpoint only; one file per POST; per-user rate limit and storage quota; at most 2 decodes at once.

**Pipeline** (`IPictureProcessor`, fail closed):
1. Check length while reading; never trust file name, extension or `Content-Type`.
2. Detect type by **magic bytes**, then read dimensions from the header **before** decoding (decompression bombs).
3. Decode fully; apply the EXIF orientation; take the first frame only.
4. **Re-encode** a new image from pixels only (JPEG quality 92; PNG stays PNG; convert to sRGB). No EXIF, GPS, XMP, IPTC, comments, embedded thumbnail or trailing bytes survive. We never write the original to disk, including temp files (buffer in memory; multipart buffering threshold above the limit).
5. Library: **SkiaSharp** (MIT). Check ImageSharp's split licence before choosing it instead.

**Storage:** name = `orders/{random 128-bit hex}`, no extension, no name, no user or order id. Root `Storage:LocalRoot`, default `%LOCALAPPDATA%\AIBookstore\files`; startup refuses a root inside wwwroot, the content root or the repository. Never served as static files. The client file name is discarded.

**Encryption:** AES-256-GCM per file; random data key, wrapped with Data Protection (purpose `order-picture`) and kept on the row; the storage key is authenticated data, so swapped files fail. The key ring is the one from sv2: never purge it, and back it up apart from the files. **Before a real parent uploads:** key ring backup restored once as a test, and consent text approved (`Orders:UploadsEnabled`, default false outside Development). Azure adds service-side encryption underneath.

**Access:** only `POST /orders/picture` with OrderId and PictureId in the body, filtered by `OwnerId`; anything else is 404. The preview embeds pictures as data URIs, so no picture has a URL. Response: `no-store`, `nosniff`, exact content type. Editor and Admin have no view of uploads.

**Logging and prompts:** never log file names, content, dimensions, storage keys, order, user or child ids, names or consent content; reasons are closed codes (`PictureRejected {Reason}`). Decoder exceptions are caught and replaced. Blob URLs contain the key and the HTTP logger records paths: redact to host and `/{blob}`, with a test. No photo, its bytes, base64 or key goes into any prompt, job payload or telemetry. Fixtures are synthetic images, never real children.

**Malware:** re-encoding is the control; Azure Defender for Storage would only see ciphertext. Keep the decoder package patched.

**Print resolution:** `PrintCheck.For(width, height, slotWidthMm, slotHeightMm)` is pure; effective DPI uses the picture as cropped to fill the slot. ≥ 250 fine; 150 to 249 "may look soft"; < 150 strong warning, ordering needs a tick. Never refused, never upscaled silently. Warnings are text, not colour alone. Assume 210×210 mm until the trim size is decided.

## 4. The order snapshot
`OrderSnapshot` is written once, at Place. **Rendering reads only the snapshot and the assets it lists**: never the catalog, resx files or child profile. Editing, renaming or re-versioning a story, deleting the child profile or changing the UI language changes no order.

| Field | Content |
|---|---|
| Schema, layout version | snapshot format; renderer layout |
| Story | source (library or custom), key, version, language, age group |
| Title | book title in the book language, `{name}` kept |
| Pages | the **page layout**: for each page number, kind, text (wording already chosen, `{name}` kept), `HasPicture`, slot |
| Book texts | cover, dedication, "belongs to" and imprint (rights, source, AI notice) sentences as printed |
| Name, wording | name stored **once**, here; wording `Boy`, `Girl` or `Neutral` |
| Choices | size, cover theme |
| Pictures | per slot: kind (illustration or photo), asset id, SHA-256, type, width, height, `LowResAccepted`; picture count |
| Consent | `ConsentRecord` id, purpose, notice version (when photos are used) |
| Time | placed at |

- The whole snapshot is one JSON document **encrypted** with Data Protection (purpose `order-snapshot`): it holds the name and, for custom stories, private text. No part is logged or put in a URL.
- No update operation exists, and the DbContext refuses a changed snapshot. It is deleted on cancel and account deletion.
- Illustrations are stored once under their content hash and never overwritten; one referenced by an order is not deleted. A regenerated image is a new asset.
- Fonts and layout: a change that would alter output gets a new layout version; old versions stay while orders use them.
- A missing or altered asset (hash mismatch) fails the render; nothing is substituted.
- A new story version does not affect the order. Only a deliberate **legal or safety block** of a version stops rendering, and the parent is told.
- **Limit:** photos are deleted 30 days after `Ready`. After that the order is a record and can no longer be produced with its photos; it says so, and a reorder needs a new upload.

## 5. Titles
Shop languages are `de` and `en`. Every library story has **both** titles, even when its text exists in one language only.

```json
"titles": {
  "de": { "text": "{name} und die silberne Spur", "shopText": "Die silberne Spur", "approvedBy": "…", "approvedAtUtc": "…" },
  "en": { "text": "{name} and the Silver Trail", "shopText": "The Silver Trail", "approvedBy": "…", "approvedAtUtc": "…" }
}
```

- `text` is the book title. `shopText` is used where no name is known (lists, search, page title, `alt`); it has no token and is required when `text` has one. This avoids broken German such as "von Dein Kind".
- Each is approved by an Editor. Changing it clears its approval. A model may only write `proposedTitles`, which **no display code reads** except the Editor's review; approval copies the Editor's final wording.
- Publishing needs both. Outside Development an unapproved title is never shown or indexed. A Development draft without one shows the file's `TITLE:` line with a draft badge.
- A translation approved as a title does not mean a text edition exists: the product page shows which book languages can be ordered.
- A custom story has one title, its owner's, shown only to that owner.

## 6. The name token
**One token: `{name}`.** It is allowed in the title and in story text, never in art lines. Exchanging the name is `text.Replace("{name}", name)`, nothing more: no inflection, no case change. Wording tokens `{a|b|c}` are chosen first; a name cannot contain braces, so the order is safe. `{name:gen}` from sv2 section 6 is **dropped** (never implemented).

**German genitive.** German writes "Lenas Ball" but "Max’ Ball", "Hans’ Ball" (names ending in s, ß, x, z, ce). One plain token cannot produce both. So German templates **do not use the genitive**: write "der Ball von {name}" (or "{name} hat einen Ball. Der Ball …"), which is right for every name. It can sound less literary; that is the price of plain replacement. Proper names in front of nouns with a hyphen ("{name}-Schiff") work.

**English** uses `{name}'s`, also for "James's", which is accepted usage.

**Validator** (`Personaliser.Validate` plus language; load and publish):
- both: a letter or digit directly before or after `{name}` is refused (`{name}s`, `{name}chen`);
- `de`: an apostrophe (`'` or `’`) directly after `{name}` is refused (`{name}'s`, `{name}’`);
- `en`: `{name}'s`, `{name}’s` are fine.

Templating (#52): the model replaces whole words, so "Lenas" stays and "Hans’" would become `{name}’`. The first is listed by the `GenitiveName` warning, the second by the validator; the Editor rewrites both. No automatic fix. Other German agreement problems (sv2 section 6 risks) remain.

## 7. Retention and deletion
| What | Deleted |
|---|---|
| Draft order with pictures | 14 days after last change |
| Pictures of a placed order | 30 days after `Ready`; the order and snapshot stay |
| Picture removed by parent, order cancelled, consent withdrawn | immediately |
| Account deleted | all orders, snapshots, pictures, files immediately |

Withdrawal cancels every order that has pictures and deletes them. Delete files first, then rows; a failed file delete leaves the row marked for retry. A daily `IHostedService` applies the times and removes orphan files older than 1 day. `StageAccountDeletionAsync` gains orders; files are removed before `users.DeleteAsync`. Backups: Blob soft delete ≤ 7 days, stated in the notice; the deletion ledger is re-applied after a restore. Export becomes a ZIP with the JSON (orders with snapshot contents) and the parent's pictures, built in memory, `no-store`.

## 8. Data, states and contracts
- `Order`: Id, OwnerId, State, Created/Updated/Placed/ReadyAtUtc, RowVersion; draft choices (source, story key, version, language, size, theme, dedication key, name encrypted, wording); `Snapshot` (encrypted, null until Placed). No rendered text, no PDF.
- `OrderPicture`: Id, OrderId, OwnerId, StorageKey, WrappedKey, ContentType, Width, Height, Sha256, Slot, Purpose, ConsentId, UploadedAtUtc, LowResAccepted.

States: `Draft → Placed → Ready`; `Draft|Placed|Ready → Cancelled`; untouched drafts are deleted. `Placed` fixes the snapshot. `Ready` means a test render succeeded with exactly N pages. Render failure stays `Placed` with a retry message.

Application (no packages); all async methods take `CancellationToken`, DTOs are records:
- `IOrderService`: Create, Get, List, UpdateChoices, AddPicture, RemovePicture, Place, Cancel, each with `ownerId`; closed result codes.
- `OrderSnapshotBuilder`: pure; draft + edition + plan + pictures → `OrderSnapshot`.
- `BookSizes.Automatic(paragraphs, age, language)` (null if none); `PictureCount.For(plan, age)`.
- `IPictureProcessor.ProcessAsync(Stream, ct)` → `ProcessedPicture(Bytes, ContentType, Width, Height)` or rejection.
- `IStorageService`: `SaveAsync`, `OpenReadAsync` (null if missing), `DeleteAsync` (idempotent), `ListOlderThanAsync`. Opaque bytes; encryption sits above (`IPictureStore`).
- `IBookRenderer.RenderAsync(BookRenderRequest, Stream, ct)`; the request is built from a snapshot and asset bytes only.

Registration: `AddOrders()` and `AddStorage(config)`. Now `LocalFileStorageService` (key checked against a strict pattern; write temp ciphertext, then rename). Later `BlobStorageService` (`Storage:Provider=Blob`): private container, managed identity, public access off, factory HttpClient as in `logging-design.md` section 4, no SAS links.

**PDF:** QuestPDF, Community licence (owner confirmed; set `LicenseType.Community` once in Infrastructure). Fixed pages, exactly N plus a 2-page cover. Rendered in memory on request and streamed to the owner; not stored, no name or picture data in metadata or file name.

## 9. Test-first slices
A/I/W = Application, Infrastructure, Web tests. Write red, then code.

| Round | Slices (parallel inside a round) | Needs |
|---|---|---|
| 1 | **T1** name token, **T2** size and picture count, **T3** picture processing, **T4** storage | nothing new |
| 2 | **T5** catalog metadata and titles | T1, T2 |
| 3 | **T6** order model and snapshot | T5 |
| 4 | **T7** wizard and uploads, **T8** PDF from snapshot | T7: T3, T4, T6. T8: T4, T6 |
| 5 | **T9** retention, deletion, privacy | T7 |
| 6 | **T10** custom-story orders | T7, T8, T9, sv2 S11 |

Only one slice at a time edits a given `Program.cs`, csproj, DbContext or migration set.

**T1 Name token** (`Application/Stories/`)
1. (A) `{name}` in title and body replaced everywhere; Max, Hans, Lena, a hyphenated and a non-Latin name come out unchanged.
2. (A) `{name}s` and `{name}chen` refused; apostrophe refused in `de`, `{name}'s` accepted in `en`.
3. (A) `{name:gen}` and `{name}` in an art line refused; art notes are identical for two names.

**T2 Size and picture count** (`Application/Books/`, `BookSizes`)
4. (A) Automatic size is the smallest fitting; boundary case 32/64; none gives null.
5. (A) Same size for all wordings and names; German may be larger than English.
6. (A) Custom choice: all three sizes considered at every age; too long and too short give their reason; no words lost.
7. (A) Picture count per age layout; override limits, even spread, dropped on new version.

**T3 Picture processing**
8. (I) Type by content: renamed text, SVG, GIF refused. 9. (I) Byte, side and megapixel limits; bomb refused before decode. 10. (I) EXIF, GPS, XMP, comment, thumbnail and appended bytes are gone. 11. (I) All 8 orientations come out upright. 12. (I) Corrupt input gives a code, no exception. 13. (A) DPI bands at 149/150/249/250 with crop.

**T4 Storage**
14. (I) Random keys; traversal keys refused. 15. (I) File holds no JPEG/PNG signature; round trip; altered or swapped file fails. 16. (I) Root under wwwroot or repository refused. 17. (I) Delete is idempotent; failed save leaves no file. 18. (I) One contract suite for local storage (Blob emulator later, opt-in).

**T5 Catalog metadata and titles** (extends sv2 S2)
19. (A) Publishing refused without both approved titles, `shopText` for a token title, a `bookSize` and enough approved images.
20. (A) Editing a title clears approval. 21. (W) `proposedTitles` and unapproved titles never appear in pages, search or `alt`, in both languages. 22. (I) Stored size and count match a recomputation; stale values refuse publishing.

**T6 Order model and snapshot**
23. (A) Only listed transitions. 24. (A) Forged size, option or unapproved story refused; library size is never taken from the request. 25. (A) Snapshot holds every field of section 4 and `{name}`, not the name, in title and pages. 26. (I) Snapshot and name are ciphertext; round trip. 27. (I) Editing or re-versioning the story, titles, resx text or child profile leaves the render request equal. 28. (I) Changing a placed snapshot fails. 29. (A) Preview hash mismatch refuses Place. 30. (I) Double Place gives one placement; another owner's order is not found.

**T7 Wizard and uploads**
31. (W) Anonymous is sent to login. 32. (W) Full flow without JavaScript, both languages; size shown, no size control. 33. (W) No upload without current consent, or with uploads disabled. 34. (W) Count, size, antiforgery and rate limits. 35. (W) Other parent's order or picture gives 404; Editor too. 36. (W) Names and ids never in URLs; `no-store`, `nosniff`. 37. (W) Strong low-resolution warning needs the tick.

**T8 PDF**
38. (I) Exactly 32 or 64 pages and cover 2, pictures in their slots. 39. (I) Renderer gets no catalog or localiser; output follows the snapshot. 40. (I) No name in metadata; no EXIF in embedded images. 41. (I) Missing or hash-mismatched asset, or blocked story version, fails; no partial PDF. 42. (W) Only the owner downloads; nothing left on disk.

**T9 Retention, deletion, privacy**
43. (I) Expiry times with a fake `TimeProvider`; orphans removed; referenced illustrations kept. 44. (I) Account deletion removes rows, snapshots and files; file failure is retried. 45. (I) Withdrawal deletes pictures and cancels. 46. (W) Export ZIP has only own data. 47. (W) Debug mode, success and failure: logs hold no name, story text, file name, key, id or base64. 48. (I) Blob request path is redacted. 49. (I) Order code has no reference to AI or image-generator interfaces.

**T10 Custom-story orders**
50. (W) Only the owner can order the story. 51. (W) Disabled sizes show the reason; a forged size is refused. 52. (I) Editing or deleting the story does not change a placed order; account deletion removes both.

## 10. Open questions
1. "Custom story" is read as the parent's own submitted story (sv2 section 8). Correct?
2. Should a short custom story be allowed a larger size by adding more pictures? Default: no.
3. Photos go 30 days after `Ready`, so later reprints need a new upload. Keep that?
4. Print shop or home printing; trim size and bleed?
5. Is HEIC needed (iPhone default)? It needs another decoder with its own licence and patent check.
6. Who is the controller, who reviews consent, notice and DPIA, and who approves titles in both languages?
7. Where is the key ring backed up locally? Losing it loses names, photos and order snapshots.

# Orders with picture uploads (#56)

Date 2027-01-01, branch `feat/issue-45-store-v2`. Design only. `store-v2-design.md` section 2 ("sv2") and `logging-design.md` apply. **Owner requirement: an order must handle picture uploads.**

## 0. Changes to earlier rules (owner approval: Q1)
- sv2 `ChildProfile` has no photo. It stays so: pictures belong to **one order**, never to a child profile.
- sv2 section 8 ("no uploads") still holds for submitted stories.
- An order **snapshots the child's name and wording** (encrypted), so it can be printed later. This extends the change in sv2 section 0.
- No real payment and no shipping: no address, phone or card data. "Place order" orders a PDF.

## 1. Order flow (signed-in, confirmed parent)
Accounts off (no connection string) means orders are off. Every step is a server page that works without JavaScript; each POST has antiforgery, `no-store`, ids and names in the body only.
1. **Story:** approved, or draft in Development only. Records StoryId, StoryVersion, language.
2. **Personalise:** saved child or typed name, wording, cover theme, preset dedication (`BookOptions`).
3. **Page size:** 16/32/64 from `BookSizes.Fitting` only; a forged size is refused.
4. **Pictures** (optional): consent, upload, remove, choose slot.
5. **Preview:** rendered pages with pictures and print warnings. Personalised HTML is never stored or cached.
6. **Place order:** summary, "no payment is taken", confirm. The server revalidates story, size, options, pictures and consent, then fixes the order. A repeated POST changes nothing.

The wizard is one `Draft` order in the database, so no name sits in session or cookie. The current order travels in a hidden field. `My orders` lists orders by date and story title.

## 2. What an uploaded picture is for
| | A: photo printed in the book | B: reference for the local image model |
|---|---|---|
| Result | the real photo on a chosen page | drawn character that resembles the child |
| Child data | stored, printed | also processed by a model; likeness kept in generated images |
| Risk | low, predictable | likeness quality unproven; wrong or unsettling images; biometric question for the lawyer |
| Effort | upload + PDF | ComfyUI job per order, GPU queue, human review, deletion of all derived files |

**Recommendation: A only in this version.** One photo in a "This book belongs to" frame on page 2, plus up to 3 on `Picture` pages (never replacing text). B is a later, separate decision after a test with adult or synthetic faces. Store `Purpose` per picture so B needs no rework; B consent never follows from A consent. Under A **no upload reaches any model** (no `IAiClient`, no `IImageGenerator`).

**Consent** (unticked box, shown before the first upload, `ConsentRecord` purpose `order-photo`, versioned, de and en). The notice must say:
- who the controller is; the pictures are used only to make this book; stored encrypted on our systems; not used for training, advertising or AI; not shared with others;
- when they are deleted (section 5), how to withdraw, and that a downloaded or printed PDF is outside our reach;
- the declaration: "I have parental responsibility for the children shown, or their parents' permission; anyone else shown agrees; I may use this picture."
- Ask for no nude or bathing pictures and no documents, school names or house numbers in view.

Draft legal basis GDPR Art. 6(1)(a), parental consent; a lawyer confirms text and basis (Art. 8, 9, DPIA).

## 3. Secure upload
**Limits:** JPEG or PNG only; 10 MB per file; at most 4 pictures and 40 MB per order; width and height each ≤ 8,000 px and ≤ 40 megapixels. HEIC, GIF, WebP, SVG, PDF: refused with a plain message (Q4). Kestrel and form limits set on this endpoint only; one file per POST; per-user rate limit and storage quota; at most 2 decodes at once.

**Pipeline** (`IPictureProcessor`, fail closed):
1. Check length while reading; never trust file name, extension or `Content-Type`.
2. Detect type by **magic bytes**, then read dimensions from the header **before** decoding (decompression bombs).
3. Decode fully; apply the EXIF orientation; take the first frame only.
4. **Re-encode** a new image from pixels only (JPEG quality 92; PNG stays PNG; convert to sRGB). No EXIF, GPS, XMP, IPTC, comments, embedded thumbnail or trailing bytes survive. The original is never written to disk by us, including temp files (buffer in memory; multipart buffering threshold above the limit).
5. Library: **SkiaSharp** (MIT) proposed. Check for ImageSharp's split licence before choosing it instead.

**Storage:** name = `orders/{random 128-bit hex}`, no extension, no name, no user or order id. Root `Storage:LocalRoot`, default `%LOCALAPPDATA%\AIBookstore\files`; startup refuses a root inside wwwroot, the content root or the repository. Never served as static files. The client file name is discarded.

**Encryption:** AES-256-GCM per file; random data key, wrapped with Data Protection (purpose `order-picture`) and kept on the row; the storage key is authenticated data, so swapped files fail. The key ring is the one from sv2: never purge it. Azure adds service-side encryption underneath.

**Access:** only `POST /orders/picture` with OrderId and PictureId in the body, filtered by `OwnerId`; anything else is 404. The preview embeds pictures as data URIs, so no picture has a URL. Response: `no-store`, `nosniff`, exact content type. Editor and Admin have no view of uploads.

**Logging and prompts:** never log file names, content, dimensions, storage keys, order, user or child ids, names or consent content; reasons are closed codes (`PictureRejected {Reason}`). Decoder exceptions are caught and replaced. Blob URLs contain the key, and the HTTP logger records paths: add a redaction rule for the storage client that logs the host and `/{blob}` only, with a test. No photo, its bytes, base64 or key goes into any prompt, prompt log, job payload or telemetry. Fixtures are synthetic images, never real children.

**Malware:** re-encoding is the control here; Azure Defender for Storage would only see ciphertext. Keep the decoder package patched.

## 4. Print resolution
`PrintCheck.For(width, height, slotWidthMm, slotHeightMm)` is pure; effective DPI uses the picture as cropped to fill the slot.
- ≥ 250 DPI: fine. 150 to 249: warning, "may look soft". < 150: strong warning; ordering needs an explicit tick. Never refused, never upscaled silently.
- Warnings show text, not colour alone, after upload, in preview and before placing. A changed slot recomputes them.
- Trim size is open (Q3); assume 210×210 mm, so a full page needs about 2,070 px square at 250 DPI (without bleed).

## 5. Retention and deletion
| What | Deleted |
|---|---|
| Pictures of a Draft | 14 days after last change, with the draft (Q2) |
| Pictures of a placed order | 30 days after `Ready` (Q2); the order row stays, without pictures |
| Picture removed by parent, order cancelled, consent withdrawn | immediately |
| Account deleted | all orders, pictures, files immediately |

Withdrawal cancels every order that has pictures and deletes them. Delete files first, then rows; a failed file delete leaves the row marked for retry. A daily `IHostedService` applies the times and removes orphan files older than 1 day. `StageAccountDeletionAsync` gains orders; files are removed before `users.DeleteAsync`. Backups: Blob soft delete ≤ 7 days, stated in the notice; the deletion ledger is re-applied after a restore. Export becomes a ZIP with the JSON and the parent's pictures, built in memory, `no-store`.

## 6. Data and states
- `Order`: Id, OwnerId, StoryId, StoryVersion, Language, PageCount, CoverTheme, DedicationKey, ChildName (encrypted), Wording, State, Created/Updated/Placed/ReadyAtUtc, RowVersion. No rendered text, no PDF.
- `OrderPicture`: Id, OrderId, OwnerId, StorageKey, WrappedKey, ContentType, Width, Height, Slot, Purpose, ConsentId, UploadedAtUtc, LowResAccepted.

States: `Draft → Placed → Ready`; `Draft|Placed|Ready → Cancelled`; untouched drafts are deleted. `Placed` is immutable. `Ready` means a test render succeeded with exactly N pages. Render failure stays `Placed` with a retry message. With no payment or printing there are no paid or shipped states. If the story version is withdrawn, the order cannot be rendered: tell the parent.

## 7. Contracts
Application (no packages); all async methods take `CancellationToken`, DTOs are records:
- `IOrderService`: Create, Get, List, UpdateChoices, AddPicture, RemovePicture, Place, Cancel, each with `ownerId`; results are closed codes.
- `IPictureProcessor.ProcessAsync(Stream, ct)` → `ProcessedPicture(Bytes, ContentType, Width, Height)` or rejection.
- `IStorageService`: `SaveAsync(key, ReadOnlyMemory<byte>, ct)`, `OpenReadAsync(key, ct)` (null if missing), `DeleteAsync(key, ct)` (idempotent), `ListOlderThanAsync(cutoff, ct)`. It stores opaque bytes; encryption sits above it (`IPictureStore`), so both backends behave alike.
- `IBookRenderer.RenderAsync(BookRenderRequest, Stream, ct)`.

Registration: `AddOrders()` and `AddStorage(config)`. Now `LocalFileStorageService` (key checked against a strict pattern; write temp ciphertext, then rename). Later `BlobStorageService` (`Storage:Provider=Blob`): private container, managed identity, public access off, factory HttpClient as in `logging-design.md` section 4, no SAS links.

**PDF:** QuestPDF, Community licence (owner confirmed it applies; set `LicenseType.Community` once in Infrastructure). Fixed pages from `BookPlanner`, exactly N plus a 2-page cover, as in sv2 sections 7 and 9. Rendered in memory on request and streamed to the owner; not stored, no name or picture data in metadata or file name.

## 8. Test-first slices
A/I/W = Application, Infrastructure, Web tests. Write red, then code. Order: O1, then O2 and O3 in parallel, then O4, O5, O6. One slice at a time edits `Program.cs`, csproj, DbContext or migrations.

**O1 Order model and states**
1. (A) Only listed transitions; Placed is immutable. 2. (A) Forged size, option or unapproved story refused. 3. (I) Name is ciphertext in the database; round trip. 4. (I) Another owner's order is not found. 5. (I) Double Place gives one placement.

**O2 Processing** (Application rules, Infrastructure decoder)
6. (I) Type by content: renamed text, SVG, GIF refused. 7. (I) Byte, side and megapixel limits; bomb refused before decode. 8. (I) EXIF, GPS, XMP, comment, thumbnail and appended bytes are gone. 9. (I) All 8 orientations come out upright. 10. (I) Truncated or corrupt input gives a code, no exception. 11. (A) DPI bands at 149/150/249/250 with crop.

**O3 Storage**
12. (I) Random keys; traversal keys refused. 13. (I) File holds no JPEG/PNG signature; round trip; altered or swapped file fails. 14. (I) Root under wwwroot or repository refused. 15. (I) Delete is idempotent; failed save leaves no file. 16. (I) One contract suite runs on local storage (Blob against the emulator later, opt-in).

**O4 Wizard and uploads**
17. (W) Anonymous is sent to login. 18. (W) Full flow without JavaScript, both languages. 19. (W) No upload without current consent. 20. (W) Count, size, antiforgery and rate limits. 21. (W) Other parent's order or picture gives 404; Editor too. 22. (W) Names and ids never in URLs; `no-store`, `nosniff`. 23. (W) Strong low-resolution warning needs the tick.

**O5 Retention, deletion, privacy**
24. (I) Expiry times with a fake `TimeProvider`; orphans removed. 25. (I) Account deletion removes rows and files; file failure is retried. 26. (I) Withdrawal deletes pictures and cancels. 27. (W) Export ZIP has only own data. 28. (W) Debug mode, success and failure: logs hold no name, file name, key, id or base64. 29. (I) Blob request path is redacted. 30. (I) Order code has no reference to AI or image-generator interfaces.

**O6 PDF**
31. (I) Exactly 16, 32, 64 pages and cover 2, with pictures in slots. 32. (I) No name in metadata; no EXIF in embedded images. 33. (W) Only the owner downloads; nothing left on disk. 34. (I) Missing or unreadable picture fails the render; no partial PDF.

## 9. Open questions
1. Approve section 0 (order photo, stored name)? Confirm recommendation A, with B later?
2. Are 14 days (drafts) and 30 days (after Ready) right? Re-download after that renders without photos: acceptable, or keep longer?
3. Print shop or home printing; trim size and bleed?
4. Is HEIC needed (iPhone default)? It needs another decoder with its own licence and patent check.
5. Who is the controller, and who reviews consent, notice and DPIA before real parents upload?
6. May staff ever see an uploaded picture (support)? Default: no.
7. Where will the key ring be backed up locally? Losing it loses names and pictures.

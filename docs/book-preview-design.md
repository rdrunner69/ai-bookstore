# Book preview (page turn) and DOCX export

Date 2027-01-02, branch `feat/book-preview`. Design only, nothing built or tested. Extends `order-design.md` and `store-v2-design.md`; their privacy and draft rules apply unchanged.

## 0. What exists today
- `BookPlanner.Plan(paragraphs, ageGroup, language, pageCount)` returns exactly 32 or 64 interior `BookPage`s (Title, Dedication, Text, Picture, End) with `HasPicture`. Nothing displays them yet.
- The read page and the personalise preview use `PageSplitter` (story pages, not book pages). **Both stay unchanged.**
- Art is the drawn SVG (`_Art`, `_Cover`, `CoverArt`). There are no generated illustrations.
- Order pictures have processing and encrypted storage. There is no order, snapshot or PDF code yet (`order-design.md` T6 to T8).
- The app has no `wwwroot`, no static file middleware, no script at all, and no HTMX reference.

## 1. Decisions
| # | Decision | Reason |
|---|---|---|
| D1 | One page model, `BookDocument`, feeds the preview and the DOCX (and should feed the PDF in T8). | Page N holds the same content everywhere. |
| D2 | Page breaks come only from `BookPlanner`. Page geometry never moves text between pages; it decides only whether a page **fits**. | A change of trim size cannot re-paginate a book. |
| D3 | The plan is made from the text with tokens; personalisation is applied page by page afterwards. | Same size and breaks for every child. |
| D4 | Size is `BookSizes.Automatic` in the language of the text actually shown (`ParsedStory.Language` after `LocaliseAsync`). | Rule of `order-design.md` section 2. |
| D4a | A story too short for 32 pages gets a screen-only page-turn preview (`ScreenPreview`, the former 16 sheet layout; `BookDocument.ScreenOnly`). The preview and product pages say it is too short for a printed book and offer no print, order or page count. Stories too long, or too short even for this layout, have no preview. | Owner decision, #83: 32 pages is the minimum for print and order only. |
| D5 | Plain CSS and one small script served from `wwwroot`. No HTMX, no library, no CDN. | All pages arrive in one response, so there is nothing to fetch. HTMX history caching could also put a child's name into `localStorage`. |
| D6 | "Breaks match" means same content per page, **not** same line breaks. Browser and Word wrap lines differently. | Honest limit of both formats. |
| D7 | The DOCX is the **interior only** (N pages, no cover, no spine). The print file remains the PDF. | DOCX has no bleed or colour profile and is editable by anyone. |

## 2. Shared page model (`Application/Books/`)
Records; no packages; no I/O.

- `BookDocument(Title, Language, AgeGroup, IsDraft, CoverArt Cover, IReadOnlyList<BookSheet> Pages)`
- `BookSheet(int Number, BookPageKind Kind, IReadOnlyList<string> Paragraphs, BookImage? Image)`, side is derived: odd = right, even = left.
- `BookImage` is one of `Drawing(CoverArt)` or `Photo(ReadOnlyMemory<byte> Bytes, string ContentType, int Width, int Height)`. `Photo.ToString()` must not expose bytes.
- `CoverArt` moves from `Web/Models` to `Application/Books` (unchanged hash and `ForPage`). Drawing on sheet N is `ForPage(N)`.
- `BookTexts(Dedication?, Imprint lines)`: printed sentences in the **book language**, from `IBookTextSource.For(language, dedicationKey, StoryTranslation translation)`, implemented in Infrastructure over `Resources/Book.resx` + `.en.resx`. Imprint: rights, source, AI or translation notice.
- `IBookDocumentBuilder` (pure): `BookDocumentResult Build(BookSource source)`, where `BookSource` holds the parsed localised story, id, draft flag, optional `(ChildName, ChildWording)`, dedication key and translation state. Result is a document or a closed reason: `TooLong`, `TooShort`, `InvalidStory`, `NameRequired`.
- `Spreads.Of(pages)`: page 1 alone on the right, then 2|3, 4|5, and page N alone on the left. N/2 + 1 spreads.

Rules: a template with no name gets the sample name and neutral wording, as on the read page. Art notes are **never** shown or exported. A `Picture` page has an image and no text. A `Text` page has an image only if `HasPicture`. Title page: title plus image. End page: imprint lines.

## 3. Page geometry (configurable)
POD research (`docs/pod-layout.md`) runs in parallel; these are placeholders, changed in configuration only.

`BookLayoutOptions`, section `Book:Layout`, validated at startup:

| Key | Default |
|---|---|
| `TrimWidthMm`, `TrimHeightMm` | 210, 210 |
| `BleedMm` | 0 |
| `MarginTopMm`, `MarginBottomMm`, `MarginOuterMm` | 15 |
| `MarginInnerMm` | 18 |
| `GutterMm` | 0 |
| `FontFamily` | Georgia |
| `FontPt` preschool / class1-4 / age11-14 / age15-18 | 24 / 18 / 13 / 11.5 |
| `LineSpacing` | 1.35 |
| `MinPictureHeightMm` | 30 |

Validation: all sizes positive, bleed not negative, content box at least 60 x 60 mm, trim within Word's 558 mm page limit.

`PageFit.Check(sheet, ageGroup, layout)` (pure) estimates text height line by line **per paragraph** (average character width 0.5 em), and returns `PictureHeightMm` (the space left, capped at 60% of the content height) or `Overflow`. Text is never shrunk or cut. A picture is never silently dropped. The estimate is deliberately conservative, because one overflowing page in Word shifts every later page.

`PrintCheck.PageSideMm` (210) should later read the same options; not part of this work.

## 4. Web preview
### 4.1 Routes and access
| Route | Who | Notes |
|---|---|---|
| `GET /stories/{id}/book` | as the read page | listed ids only; drafts only in Development; 404 otherwise. Suffix handled like `/pages/{n}` in `StorefrontController`. |
| `POST /personalise/book` | anyone, as `/personalise` | antiforgery, `no-store`, name read from the body, not model-bound, never logged. |
| `POST /orders/book` (later) | owner only | `OrderId` in the body; another parent, Editor and Admin get 404; `no-store`, `nosniff`. Built from the snapshot only. |

- The personalise result gets a "See it as a book" form carrying `storyId`, `wording` and `childName` in hidden fields. This is acceptable because the name is already on that `no-store` page; it never goes into a URL, cookie, storage API or `data-` attribute.
- Uploaded pictures have no URL: they are embedded as data URIs (order design 3.3). To keep the response small, the preview embeds a copy of at most 1200 px per side, made in memory and never stored.
- A story with no fitting size shows a translated explanation and a link to the read page, status 200. It shows no partial book.

### 4.2 Markup, style, script
- `Views/Shared/_Book.cshtml` renders **all** sheets in DOM order as `<ol class="book"><li class="sheet" data-side="left|right">`. Without JavaScript this is a readable vertical list. Text goes through Razor encoding, never `Html.Raw`.
- `wwwroot/css/book.css`, `wwwroot/js/book.js`; `Program.cs` adds `UseStaticFiles()`. No inline script or `on*` attributes, so a strict CSP stays possible.
- Page boxes use the layout's aspect ratio and margins as CSS variables. Font size is relative to page width (container units) so the proportion matches print. Below a readable minimum (1rem) the page grows and scrolls instead of clipping.
- The script adds `is-paged`, shows one spread, and hides the others with `hidden`.
- **Page turn:** a leaf rotates around the spine with CSS 3D (`rotateY`, about 500 ms, transform and opacity only). Input during a turn finishes it at once. No `transitionend` means a timeout completes it.
- **Below 800 px:** one page at a time, short slide, no 3D.
- **`prefers-reduced-motion: reduce`:** instant change, no transform; the script also checks `matchMedia` and skips the leaf.
- **Controls:** visible Previous/Next buttons (44 px), ArrowLeft/Right and PageUp/Down, Home/End. Keys are ignored with modifiers or when focus is in a form field. Optional horizontal swipe; vertical scrolling stays.
- **Screen readers:** a polite live region announces "Pages 2 to 3 of 32"; hidden sheets are out of the tree; drawings stay `aria-hidden`; photos get a translated `alt` without the child's name. Label templates are rendered server-side from `.resx` (de and en); the script holds no visible text.

## 5. DOCX export
- Package `DocumentFormat.OpenXml` (Open XML SDK, MIT) in **Infrastructure** only; pin the current stable 3.x and record it in the PR.
- Application: `IBookDocxWriter.WriteAsync(BookDocument, BookLayoutOptions, Stream, CancellationToken)`. Registered in `AddInfrastructureServices()` or an `AddBooks()` beside it.
- Rendered into a `MemoryStream`, streamed, never written to disk or stored.

**Structure**
- One section. Page size = trim + bleed (width: one outer edge; height: both). Margins include bleed. `w:mirrorMargins` in settings, gutter from options. Page 1 is a right page.
- Each sheet starts with a paragraph with `PageBreakBefore` (pages 2 to N). No empty break paragraphs, no trailing paragraph that can create page N+1.
- Styles `BookTitle`, `BookText`, `BookDedication`, `BookImprint`; font, size and spacing from options; `w:lang` set to `de-DE` or `en-GB`; widow and orphan control off.
- Images are inline (not floating), with the height from `PageFit` and a centred crop for photos. Unique drawing ids; empty alt text for drawings.
- Drawings need raster images: `IDrawingRasterizer` (Infrastructure, SkiaSharp) fills the palette colour and composes one of 10 transparent motif PNGs, exported once from `_Art.cshtml` and embedded as resources. A palette test guards against drift from the CSS colours.
- Text is added only through SDK element objects (never XML strings). Characters invalid in XML are removed first.

**Privacy**
- File name is the constant `book.docx`. Core and app properties carry no title, author, name or id (the title may contain the name).
- Photos are the already re-encoded pictures; nothing else from the upload exists.
- Logs: closed codes and page count only.

**Access:** `POST /stories/book/docx` (`storyId` in the body), `POST /personalise/book/docx` (same fields as the preview), later `POST /orders/docx` (owner only). All antiforgery, `no-store`, `nosniff`, content type `application/vnd.openxmlformats-officedocument.wordprocessingml.document`, `attachment`, per-client rate limit, at most 2 renders at once. Feature flag `Book:DocxExport`, **off outside Development** until open question 1 is answered; off means 404 and no button.

`PageFit` overflow refuses the export with a translated message; the preview still works.

## 6. Slices
One card each, in order. Tester writes red tests first. A/I/W = Application, Infrastructure, Web tests. Names follow `Method_Condition_ExpectedResult`.

### S1 Page model and builder (A)
1. `Build_ValidStory_ReturnsExactlyTheAutomaticSizeNumberedFromOne`
2. `Build_AnyStory_KindsAndImagesMatchThePlan`
3. `Build_TwoDifferentNames_ProducesIdenticalPageBreaks`
4. `Build_TemplateWithName_LeavesNoTokenOnAnyPage`
5. `Build_TemplateWithoutName_UsesSampleNameAndNeutralWording`
6. `Build_StoryWithArtLines_ExposesNoArtNoteText`
7. `Build_FallbackTranslation_PlansInTheLanguageOfTheShownText`
8. `Build_NoFittingSize_ReturnsReasonAndNoPages`
9. `Of_SixteenPages_ReturnsNineSpreadsWithSinglesAtBothEnds`
10. `ForPage_MovedCoverArt_GivesSamePaletteAndMotifAsBefore`

### S2 Book texts (A, I)
11. `For_GermanBookWithEnglishUi_ReturnsGermanTexts` (and the reverse)
12. `For_UnknownDedicationKey_IsRefused`
13. `For_MachineTranslation_ImprintContainsTheNotice`
14. `Resx_BookTexts_GermanAndEnglishHaveTheSameKeys`

### S3 Static preview, library books (W)
15. `Book_ListedStory_RendersAllSheetsInOrderWithSides`
16. `Book_UnknownOrUnlistedId_ReturnsNotFound`
17. `Book_DraftOutsideDevelopment_ReturnsNotFound`
18. `Book_NoFittingSize_ShowsTranslatedMessageAndNoSheets`
19. `Book_StoryTextWithMarkup_IsEncoded`
20. `Book_GermanAndEnglishUi_LabelsAreTranslated`
21. `Book_Response_ReferencesOnlyLocalAssetsAndNoInlineScript`
22. `StaticFiles_BookCssAndScript_AreServed`
23. `Pages_ReadAndProduct_StillBehaveAsBefore` (existing tests stay green)

Add a "See as book" link on the product page in this slice.

### S4 Page turn (W plus browser checklist)
Server tests: 24. `Book_Controls_HaveAccessibleNamesAndALiveRegion` 25. `BookCss_ReducedMotion_DisablesTransforms` 26. `BookScript_Source_UsesNoStorageNetworkOrEvalApis` (`localStorage`, `sessionStorage`, `fetch`, `XMLHttpRequest`, `eval`, `innerHTML`, `http:`).

There is no JavaScript test runner, and adding one is not proposed. Record this manual or `browser`-tool checklist in the PR: spreads at 1280 px; single page at 375 px; all keys; first and last page buttons disabled; fast repeated input; reduced motion; no-JavaScript list; 200% zoom; a screen-reader announcement; longest age15-18 page not clipped.

### S5 Personalised preview (W)
27. `PersonaliseBook_ValidPost_ShowsNameOnSheetsWithNoStore`
28. `PersonaliseBook_MissingAntiforgery_IsRejected`
29. `PersonaliseBook_InvalidName_ShowsErrorAndNoBook`
30. `PersonaliseBook_NonTemplateOrUnlistedId_ReturnsNotFound`
31. `PersonaliseBook_Response_HasNameInNoUrlCookieOrDataAttribute`
32. `PersonaliseBook_DebugLogging_LogsNeitherNameNorStoryText`

### S6 Geometry and fit (A)
33. `Validate_InvalidGeometry_FailsStartup` (theory)
34. `Check_ShortPreschoolPage_LeavesLargePicture`
35. `Check_FullAge15Page_FitsDefaultGeometryWithMinimumPicture`
36. `Check_ManyShortParagraphs_CountsEachAsAtLeastOneLine`
37. `Check_TextLargerThanPage_ReturnsOverflow`
38. `Check_LargerTrim_NeverReducesThePictureHeight`
39. `Build_DifferentLayouts_GiveIdenticalPageContent`
40. `Check_EveryLibraryStory_ReportsOverflows` (opt-in, needs the story library)

Run 40 before S7. If real stories overflow the default, tune margins or font with the POD result, never by moving text.

### S7 DOCX writer (I)
41. `WriteAsync_ValidBook_PassesOpenXmlValidator`
42. `WriteAsync_NPages_HasExactlyNMinusOnePageBreaks` (32, 64)
43. `WriteAsync_EachPage_HoldsTheSameTextAsTheDocument`
44. `WriteAsync_Layout_SetsPageSizeMarginsMirrorAndBleed`
45. `WriteAsync_Drawings_EmbedOnePngPerPictureWithUniqueIds`
46. `WriteAsync_Photo_EmbedsBytesCroppedWithoutStretching`
47. `WriteAsync_PersonalisedBook_HasNoNameInPackagePropertiesOrPartNames`
48. `WriteAsync_InvalidXmlCharacters_AreRemoved`
49. `WriteAsync_Overflow_FailsAndWritesNothing`
50. `WriteAsync_Cancelled_Throws`
51. `Rasterize_EveryPaletteAndMotif_ReturnsPngWithExpectedColour`
52. `WriteAsync_LibreOfficeConversion_GivesExactlyNPages` (opt-in; skipped and reported as skipped without LibreOffice)

Also open one 64-page age15-18 and one preschool file in Word and record the page count in the PR. The validator cannot prove pagination.

### S8 DOCX download (W)
53. `Docx_FlagOff_ReturnsNotFoundAndHidesButtons`
54. `Docx_Library_ReturnsAttachmentNamedBookDocxWithNoStore`
55. `Docx_Personalised_ContainsNameOnlyInDocumentBody`
56. `Docx_MissingAntiforgery_IsRejected`
57. `Docx_DraftOutsideDevelopment_ReturnsNotFound`
58. `Docx_RateExceeded_ReturnsTooManyRequests`
59. `Docx_Overflow_ShowsTranslatedMessage`
60. `Docx_And_Preview_SameStory_HaveSameTextPerPage`

### S9 Order preview and export (I, W). Blocked by `order-design.md` T6 and T7
`BookSource` from `OrderSnapshot` plus decrypted asset bytes; the builder uses the snapshot's page layout and **does not re-plan**.
61. `Build_FromSnapshot_IgnoresLaterCatalogAndResourceChanges`
62. `OrderBook_OtherOwnerEditorOrAnonymous_GetsNothing`
63. `OrderBook_Photos_AreDataUrisAtMost1200Pixels`
64. `OrderBook_MissingOrAlteredPicture_FailsWithoutSubstitute`
65. `OrderDocx_Photos_SitInTheirSlots`
66. `OrderBook_Logs_HoldNoNameKeyIdOrBytes`

## 7. Changes needed in other documents
- `order-design.md` T8: the PDF renderer should consume `BookDocument`, so all three outputs agree. Its step 5 (preview) is delivered by S9.
- `order-design.md` section 7: a DOCX is like a PDF, outside our reach after download; the consent notice should say so.
- `pod-layout.md` should give values for every key in section 3, and say whether a 2-page cover is a separate file.

## 8. Open questions
1. Who may download the DOCX, and when? A full, editable copy of a book for free may not be wanted. Default: Development only.
2. Should a parent get DOCX at all for orders with photos, or is it an operator/print tool? Default: owner of the order only.
3. May the preview of a library story show the whole book publicly? Default: yes, because the read page already shows the full text.
4. Fonts: Georgia is not embedded; on a machine without it Word substitutes and pages may overflow. Is an embeddable, licensed font wanted?
5. The task names "Razor + HTMX"; HTMX is not in the app and this design does not need it (D5). Objections?

## 9. Risks
- **Pagination in Word is not guaranteed.** It depends on the fit estimate, the installed font and the program. S6 test 40 and S7 test 52 measure it.
- Age 15-18 pages near 300 words leave little room for a picture on a small trim size. A5 may not fit; decide with the POD result.
- A 64-page preview with 4 photos is a large response; the 1200 px copies limit it.

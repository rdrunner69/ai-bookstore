# Print on demand: requirements and picture book layout

As of 2027-01-02. Research and proposal only: no code, account, quote or order. Not legal advice.

Marks: **[V]** read on the provider's own page or guide on 2027-01-02. **[S]** seen only as a search excerpt. **[U]** not verified. **[P]** our proposal. **[D]** derived from verified numbers.

## 1. Summary
- **A 16 page book cannot be a hardcover** at any provider with a verified minimum (lowest is 24). It can only be a stapled booklet. Many of our stories are sized at 16 pages.
- **No PDF renderer exists yet**, so the print rules can be built in from the start.
- **[P]** Trim 210 x 210 mm, sizes 32 and 64 as hardcover, 16 only as booklet or PDF. Bleed, colour and cover geometry are a **per-provider profile**, not constants.
- **[P]** No provider is chosen. Request a printed proof from one German printer (mybuchdruck) and one provider with an order API (Gelato or Lulu) before deciding.

## 2. Providers
| Provider | Fit for a German children's book shop | Order API | Links |
|---|---|---|---|
| mybuchdruck (DE) | Thread sewing, clear print spec | [U] | [spec](https://www.mybuchdruck.de/Service-Hilfe/Druckdatenvorgaben/), [spine](https://www.mybuchdruck.de/Service-Hilfe/Buchrueckenrechner/) |
| BoD (DE, prints in Bad Hersfeld) [V] | Hardcover, thread sewn, booklet. Built for authors and publishers | none found [U] | [book](https://www.bod.de/buch-drucken), [children](https://www.bod.de/buch-drucken/kinderbuch) |
| WIRmachenDRUCK | Print shop; 21 x 21 seen for glued books [S] | [U] | [data](https://www.wir-machen-druck.ch/druckdaten-fuer-buchdruck-korrekt-anlegen.html) (Swiss site) |
| Lulu | Casewrap from 24 pages; EU production [U] | yes [V] [docs](https://api.lulu.com/docs/) | [guide](https://assets.lulu.com/media/guides/en/lulu-book-creation-guide.pdf) |
| Gelato | Hardcover and softcover photo books; EU partner for our product [U] | yes [S] | [PDF rules](https://support.gelato.com/en/articles/8996349-what-are-the-design-requirements-for-pdf-uploads) |
| Peecho | Hardcover, 200 g gloss up to 298 pages; 21 x 21 [U] | yes [S] | [hardcover](https://www.peecho.com/products/books/hardcover) |
| epubli (DE) | Hardcover starts at 36 pages [S], so not 32 | [U] | [hardcover](https://www.epubli.com/buch/hardcover), [checklist](https://epubli.zendesk.com/hc/de/articles/360004254452) |
| Amazon KDP | **Unsuitable**: hardcover needs 75 to 550 pages [V] | not a shop supplier [U] | [hardcover](https://kdp.amazon.com/en_US/help/topic/GAVW3FZZAKA2KY3B) |

Prices, shipping times, child product safety papers (GPSR) and data processing agreements were **not** compared.

## 3. Page size, bleed, margins
| Provider | Square trim | Bleed per edge | Safe distance from trim | Inside (binding) |
|---|---|---|---|---|
| mybuchdruck | square formats offered; 210 [U] | 3 mm [V] | 6 mm or more [V] | not stated [U] |
| BoD | 170 x 170 hardcover; 170 and 210 booklet [V] | 5 mm [V] | [U] | [U] |
| WIRmachenDRUCK | 170, 210 [S] | 3 mm [V] | 6 mm advised [V] | [U] |
| epubli | 210 x 210 [U] | about 3 mm [V] | "enough" [V] | [U] |
| Lulu | **216 x 216** or 191 x 191; no 210 [V] | 3.175 mm [V] | 12.7 mm [V] | minimum gutter 2 mm; 61 to 150 pages: add 3 mm, 16 mm total [V] |
| Gelato | 210 [U] | 3 mm photo book, 4 mm other products [V] | use template [V] | [U] |
| Peecho | 210 [U] | [U] | [U] | [U] |
| KDP (reference) | 216 x 216 paperback [U] | 3.2 mm top, bottom, outside [V] | 9.6 mm with bleed [V] | 9.6 mm up to 150 pages [V] |

KDP adds bleed on three edges only; the others listed with a number ask for it on all four.

**[P] Master geometry** for a 210 x 210 trim: safe area 13 mm from top, bottom and outside, **16 mm inside**, so a live area of 181 x 184 mm. Art bleeds off by the provider's value. Nothing important within 13 mm of an edge, and no face or text across the fold. For Lulu use a 216 mm profile (scale the page, do not crop).

PDF page 1 is a right page; odd pages are right, even pages left [V mybuchdruck]. So spreads are 2|3, 4|5 and so on. Deliver single pages, never spreads, without crop marks [V BoD, epubli].

## 4. Page counts per binding
Counts are interior pages. Endpapers are added by the printer and not counted [V mybuchdruck].

| Provider | Hardcover | Softcover (glued) | Booklet / stapled | Multiple of |
|---|---|---|---|---|
| BoD [V] | 24 to 900 (rounded spine from 52 [S]) | 24 to 900 | 4 to 48 | 2; thread sewn and booklet 4 |
| mybuchdruck | minimum [U] | minimum [U] | [U] | 2 glued; 4 thread sewn [V] |
| Lulu | 24 to 800 [S]; minimum 24 [V] | from 32 [V] | range [U] | [U] |
| Gelato | 30 to 200 [V], per binding [U] | 30 to 200 [V] | not checked | [U] |
| Peecho | 24 to 504 [V] | [U] | [U] | 2 [S] |
| epubli | 36 to 980 [S] | [U] | [U] | [U] |
| KDP | 75 to 550 [V] | from 24 [S] | none | 2 [U] |

**Our sizes:** 32 and 64 are multiples of 4 and work as hardcover at BoD, Lulu, Gelato and Peecho. 16 works only as booklet (BoD [V]). A short file is padded with blank pages by BoD and mybuchdruck [V]; we must never rely on that. Gelato's upload template is one PDF with the cover first and two blank pages (second and last) around the interior [V].

## 5. Images and colour
| Provider | Resolution | Colour | PDF standard |
|---|---|---|---|
| mybuchdruck [V] | 300 dpi | CMYK or grey, ISO Coated v2 (FOGRA39), no RGB | PDF/X-4 |
| BoD [V] | 300 dpi; line art 1200 | sRGB accepted and preferred; CMYK read as FOGRA39 ([PDF](https://www.bod.de/bodfiles/GLOBAL-Storage/documents/help-documents/bod-grafiken-und-farbmanagement.pdf)) | PDF; PDF/X-3 recommended [U, old document]; flatten transparency |
| Lulu [V] | 300 to 600 | sRGB, or CMYK GRACoL 2006; total ink at most 270% | PDF; flatten layers |
| epubli [V] | 300 dpi | [U] | PDF, no transparency, up to 250 MB |
| Gelato | [U] | [U] | PDF/X-4 or X-1a [U, third party] |

**Full page image at 300 dpi** [D]: 216 mm (3 mm bleed) = 2552 px square; 220 mm (5 mm) = 2599 px; Lulu 222.25 mm = 2625 px.

## 6. Fonts
- Embed every font (or convert to outlines) [V mybuchdruck, epubli, Lulu].
- **[P]** Ship the font files with the app, under SIL OFL, so output does not depend on the server. Candidates: Andika (made for beginning readers) or Atkinson Hyperlegible for text. Licence and glyph coverage (ä ö ü ß ẞ „ “ and non-Latin names) still to be checked [U].
- Black text as pure black (K only) in CMYK output; lines at least 0.25 pt [S].

## 7. Cover and spine
The cover is **one PDF, one spread**: back, spine, front, sent apart from the interior (BoD-type printers, Lulu). Gelato puts it into the single upload file (section 4).

**Softcover** [D]: width = bleed + 210 + spine + 210 + bleed; height = 210 + 2 x bleed.

**Hardcover casewrap**, mybuchdruck pattern [V for 200 x 250 and A4, D for 210 x 210]: visible cover = (2 x 216 + spine) x 215 mm; file = (472 + spine) x 255 mm, i.e. 20 mm wrap all round; keep content 25 mm from the file edge. WIRmachenDRUCK instead asks 15 mm on hardcovers and warns of an 8 mm groove beside the spine [V]. **Always take the final size from the provider's template or calculator.**

**Spine width**
- General [V mybuchdruck]: pages / 2 x paper g/m² x bulk / 1000, plus 8% for thread sewing, plus boards for hardcover.
- Lulu softcover [V]: pages / 17.48 + 1.524 mm (32 pages: 3.4 mm; 64: 5.2 mm). Hardcover: table, 6 mm for 24 to 84 pages.
- Gelato and Peecho have a cover or spine size endpoint [S].
- **No spine text**: Lulu advises none up to 80 pages [V], and all our sizes are below that.

Front: title (with name) and art. Back: short blurb, and a clear area for a barcode where the provider adds one.

## 8. Layout templates by age [P]
210 x 210 mm. Distances in mm from the top of the trimmed page. Type sizes and fit are estimates, **to be proven by render tests** with 30-character names and long German words. German word limits are the planner's (English limit less 15%).

Common to all: ragged right, left aligned; no text over busy art; text panels opaque (no transparency); page number 8 mm above the bottom safe line, outside edge, none on full art pages.

| | A. preschool | B. class1-4 | C. age11-14 | D. age15-18 |
|---|---|---|---|---|
| Words per page (de) | 34 | 76 | 170 | 255 |
| Art | full bleed, every page | top 122 mm, bleed on three edges | top 84 mm on every 2nd text page | 42 mm band at scene starts |
| Text box | bottom panel, 181 x 60 | 126 to 197, width 181 | illustrated: 89 to 197; else 13 to 197; width 150 | after art: 47 to 197; else 13 to 197; width 140 |
| Type / leading (pt) | 22 / 32 | 16 / 24 | 12.5 / 18 | 11.5 / 16.5 |
| Art size with 3 mm bleed, px at 300 dpi | 2552 x 2552 | 2552 x 1477 | 2552 x 1028 | 2552 x 532 |

```
A preschool          B class1-4           C age11-14           D age15-18
+--------------+     +--------------+     +--------------+     +--------------+
|              |     |     ART      |     |     ART      |     |  art band    |
|     ART      |     |   (bleed)    |     +--------------+     +--------------+
|              |     +--------------+     |  text text   |     |  text text   |
| [ big text ] |     |  text text   |     |  text text   |     |  text text   |
+--------------+     +------------ 5+     +------------ 5+     +------------ 5+
```

**Special pages** (all ages): page 1 title with art; page 2 dedication or "belongs to", optional photo 120 x 90 centred (4:3); pages 3 to N-1 content; page N imprint, 9 pt, bottom of the live area. **Full art pages** added by the planner use template A without the panel.

## 9. Gaps between the app and these requirements
Checked on branch `docs/pod-layout` (same as `origin/main`).

| # | App today | Needed |
|---|---|---|
| 1 | No QuestPDF package, renderer, fonts or image generator | All of sections 3 to 8 |
| 2 | Sizes 16, 32, 64; library stories get the **smallest** that fits (`BookSizes.Automatic`) | Hardcover needs 32+. Decide: minimum 32 for print, or 16 as booklet only |
| 3 | `PrintCheck.PageSideMm = 210` assumes the page is the slot | Use the real slot **including bleed** (216+), from the provider profile |
| 4 | `PrintCheck` calls 250 dpi fine, 150 to 249 soft | Providers ask 300. Either warn below 300 or record that 250 is our own limit |
| 5 | Pictures are converted to sRGB; no CMYK step | Enough for BoD and Lulu; FOGRA39 CMYK for mybuchdruck needs a conversion stage |
| 6 | Design plans QuestPDF; it offers PDF/A and PDF/UA settings, **no PDF/X found** [U] | Spike: can output pass a PDF/X-4 preflight, or is a post-processor (with its own licence) needed? |
| 7 | Cover is a 2 page file (front, back) | One spread with spine, per provider, plus trim and bleed boxes |
| 8 | Order design has no print product: binding, paper, provider, address or payment | Add when print is in scope; snapshot must record the print profile and layout version |
| 9 | PDF is built in memory and never stored | An order API normally needs the file uploaded or reachable by URL [U]: short-lived delivery, deletion rule, processor agreement; name and photo leave our systems |
| 10 | Word limits are not lowered for pages that carry art (class1-4, age11-14, age15-18) | Render tests; lower limits where template B, C or D overflows |
| 11 | Planner places art pages without regard to left and right | Check spreads: no reveal before the page turn |
| 12 | Image plan: "aim for 300 DPI", upscaling step not built | Generate or upscale to the sizes in section 8; check upscaled art by eye on a proof |

## 10. Open questions for the owner
1. Is print a 32 page minimum, or do we sell 16 page booklets?
2. German printer (manual or batch upload) or an API provider, even if its square is 216 instead of 210?
3. Hardcover only, or also softcover?
4. May a child's name and photo go to a print provider, and for how long may the print file exist?

## 11. Not verified
Gelato's cover size endpoint and Peecho's and WIRmachenDRUCK's full file guides (blocked or not read); epubli cover sizes; BoD hardcover safe distance, spine formula and current cover sizes; Lulu casewrap wrap width, saddle stitch range and EU print site; all prices. Confirm everything against the chosen provider's template and a physical proof.

# Design concept: personalised children's books (issue #40)

Clickable mock-up: [preview.html](preview.html). Audience: parents buying for their child.

## What reassures parents

| Concern | Design answer | Needed before it can be claimed |
|---|---|---|
| Age suitability | Age band on every story card and book, an age filter, length shown, "read the whole story first" | A person checks each story and sets its age band |
| Preview before buying | Live preview while typing; cover, dedication and story page shown before any payment step | Preview rendered from the real book layout |
| Privacy of the child's name | Plain note beside the field: what it is used for. Only a first name or nickname is asked; no surname, birthday or photo | A decided retention and deletion rule, and a check of logs and AI calls |
| Price clarity | One total, with format, delivery and tax, shown before checkout; no surprise extras | Real prices (none exist yet; the mock says so) |

No invented reviews, customer numbers, badges or certifications.

## Page flow

1. **Landing**: what it is, three steps, reassurance points, "Browse stories".
2. **Story library**: filter by age; pick a story.
3. **Personalise**: name, boy / girl / no preference, age group, story, theme; preview updates live.
4. **Book layouts**: cover, dedication, story page with picture area.
5. Basket and checkout: out of scope here.

## Gender and themes

- The boy / girl / no preference choice changes **wording only** (he, she, or the name itself).
- Every theme is available to every child. No theme is preselected, ordered or labelled by gender.
- "No preference" repeats the name instead of using a pronoun, so sentences stay natural.

Themes: **Forest**, **Space**, **Ocean**, **Castle**, **Meadow**. Each is a colour pair plus simple art.

## Colour and type

- Page: warm cream `#FFFAF2`; text: ink `#1F2440`; action: deep teal `#0B5D63`; accent: marigold `#F2B441` (decoration only, never text on cream).
- Theme covers use dark backgrounds with white text, chosen for WCAG AA contrast.
- Headings and book text: system serif (Georgia). Interface: system sans (Segoe UI, system-ui). No web fonts, so it works offline.
- Body text at least 16 px; book text larger with generous line spacing. Controls at least 44 px high, visible focus ring.

## Notes for implementation

- Age bands follow the story library folders: preschool, class 1-4, age 11-14, age 15-18.
- Library tags need review before launch: some stories filed as preschool are very long (The Snow Queen, about 30,800 words).
- Retellings, translations and editions need a rights check, even where the original tale is old.
- Names must be HTML-encoded on output (Razor does this by default) and length-limited; the mock allows 20 characters.
- Target stack is Razor MVC with HTMX; the mock's JavaScript only stands in for server rendering.

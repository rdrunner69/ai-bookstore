# Story structure for the story writer (#65, slice 1)

Research dated 2027-01-01. Input for the design of `StoryWriter`: outline first, then one paragraph per call from the outline plus key facts, with events and knowledge tracked.

Marks: **[C]** read in our code or library, **[S]** from a linked source, **[I]** inference or proposal of this document (not proven; tune by testing). A number without a source is **[I]**.

## 1. What the app fixes today

| Fact | Detail |
|---|---|
| Age groups [C] | `preschool`, `class1-4`, `age11-14`, `age15-18` (`PageSplitter.WordLimit`) |
| Languages [C] | `de` and `en`; the site default is `de-DE` (`Web/Program.cs`, `SiteCultures`) |
| Words per page [C] | en 40 / 90 / 200 / 300; de 85 % of that: 34 / 76 / 170 / 255 (`BookPlanner`) |
| Book sizes [C] | 16 and 32 pages for preschool; 16, 32, 64 for the others; 3 pages are fixed, so 13 / 29 / 61 text pages |
| Minimum [C] | 40 words. A 32 or 64 page book needs about 20 or 41 natural text pages, or half that many pages' worth of words |
| Genre [C] | No genre concept in the code. Only free `TAGS` in story files |
| Genre list in section 4 | [I] proposal, needs owner approval |

### 1.1 Story file format [C]

```
TITLE: The Silver Trail
TAGS: curious, nature, garden
AGE: preschool
KIND: template
---
[art: a child crouching on a garden path beside a shiny silver trail]
One rainy morning, {name} found a thin, shiny line on the path.

"Who made you?" {he|she|they} asked.

[page]
```

- Blank line separates paragraphs. `[art:]` is one line per page, no braces. `[page]` forces a break.
- Tokens: `{name}` and three-way `{boy|girl|neutral}` with whole phrases. No other braces.
- A paragraph over the page limit is split at sentence ends, so **keep every paragraph within the limit** for its age and language.
- **Privacy rule** (`story-pipeline.md` sections 3 and 4): the real child name must never reach a model. The writer works with the literal `{name}` only.

### 1.2 Library warning [C]

Folder or `AGE` is not evidence of suitability: the 16 `preschool` files have a median of about 13,600 words (3,500 to 51,000), several are Andersen tales with adult themes. Do not use library texts as style or length examples for the prompts. This matches the open age review (#34).

## 2. Length

Published ranges read by a third-party survey of publisher pages: picture books about 400 to 1,000 words on 32 pages, chapter books 5,000 to 14,000, middle grade 20,000 to 55,000, YA 50,000 and up [S1]. Our books cannot hold middle-grade or YA novels, so for 11+ the writer produces **short stories or novelettes**, not novels [I].

Targets in words of **English**; multiply by 0.85 for German to match the page limits [C]. Targets stay below the theoretical maximum because whole paragraphs leave pages partly empty [I].

| Age group | 16 pages | 32 pages | 64 pages | Words per paragraph (en / de) | Paragraphs per page |
|---|---|---|---|---|---|
| preschool | 200-400 | 500-900 | not offered | 10-35 / 10-30 | 1-2 |
| class1-4 | 400-900 | 1,200-2,200 | 2,500-4,500 | 20-60 / 20-50 | 1-3 |
| age11-14 | 1,200-2,200 | 3,000-5,000 | 6,000-10,000 | 40-120 / 35-100 | 2-4 |
| age15-18 | 1,800-3,200 | 4,000-7,000 | 8,000-15,000 | 60-150 / 50-130 | 2-4 |

**Paragraph count** [I]: `paragraphs = round(target words / mid paragraph length)`. Examples (en): preschool 16 pages, 300 words: about 12. class1-4 32 pages, 1,600 words: about 40. age11-14 32 pages, 4,000 words: about 50. age15-18 32 pages, 5,500 words: about 55. The dialogue-heavy upper ages will have more, shorter paragraphs; treat the count as a budget of words, not a fixed number. After writing, code must run `BookPlanner.Plan` and check the requested size [I].

## 3. By age group

### 3.1 Sentence level

| Age group | Mean words per sentence | Longest | Language [I unless marked] |
|---|---|---|---|
| preschool (read aloud) | 5-9 | 14 | Concrete nouns, repetition, sound words, one idea per sentence, present or simple past |
| class1-4 | 6-10 | 16 | Common words, direct speech, few subordinate clauses |
| age11-14 | 9-15 | 25 | Varied rhythm, some figurative language, new words explained by context |
| age15-18 | 11-18 | 35 | Adult syntax, subtext, free indirect speech |

- German early-reader advice: short simple sentences of about 5 to 8 words on average with familiar words [S2]. For the very first readers, Brügelmann and Brinkmann recommend 8 to 16 pages with 1 to 5 words per page [S2, quoting them]. That is below our `class1-4` level, which therefore means "read with help or confident by class 2+".
- German readability gauges quoted for primary-school books: LIX below 25, Flesch-Amstad 85-95 [S3, search snippet only, page text not verified]. LIX = words/sentences + 100 × (words over 6 letters)/words [S4]. It is cheap to compute in C#, so use it as a warning, not a gate [I].
- German: avoid long compounds and Konjunktiv I for the two younger groups; use Perfekt in speech and Präteritum in narration [I]. Write German directly rather than translating, where the model is good enough [I].

### 3.2 Structure and themes

| Age group | Structure | Cast and places | Themes | Avoid |
|---|---|---|---|---|
| preschool | One problem, three similar tries with a refrain, small surprise, safe return | 1 hero, 1-3 others, 1-2 places | Friendship, family, new things, feelings, bedtime, curiosity | Death, real danger, lasting fear, irony, flashbacks |
| class1-4 | Beginning, problem, 2-3 attempts, setback, solution by the hero | 2-5 characters, 2-4 places, chapters of 4-8 paragraphs on long books | School, fairness, courage, animals, discovery, mysteries | Graphic violence, hopeless endings, shaming morals |
| age11-14 | Three acts, midpoint turn, one subplot, hero's choice decides the climax | 3-7 characters | Belonging, identity, loyalty, honesty, responsibility, loss handled with support | Explicit sex, gore, glorified self-harm or drugs |
| age15-18 | Three or four acts, internal arc as important as the plot, open but earned ending allowed | 3-8 characters, viewpoint may be restricted | Identity, first love, justice, grief, future, moral ambiguity | Explicit sex, method detail for self-harm, suicide or weapons; hate presented approvingly |

The "goal, several attempts, consequence, resolution" shape follows story grammar (setting, initiating event, internal response, attempt, consequence, reaction) [S5] and common picture-book craft advice of three failed or partial tries [S6]. The age split, the themes and the avoid list are [I] and an editorial policy for the owner to confirm. A person must review every generated story before it is offered [I].

## 4. By genre

Proposed closed list [I]. Beats are given in order; each beat becomes one or more outline events. Share = rough part of the word budget.

| Genre | Beats (share) | Must have | Youngest fit and adaptation |
|---|---|---|---|
| Adventure | Home and wish (15), call or loss (10), journey with 2-3 obstacles (45), hardest moment (15), solution and return (15) | Clear goal, visible map of places | preschool: garden-sized journey, no villain |
| Fantasy / fairy tale | Ordinary world and rule of magic (15), problem (10), three trials (45), clever or kind act (20), new order (10) | Magic rules stated once and never broken | all ages |
| Mystery | Puzzle (15), clues 1-3 and one false trail (50), insight (20), explanation (15) | Every clue used in the solution is shown before it; track who knows what | class1-4 and up; preschool: "who made this?" with no wrongdoing |
| Animal / nature | Curiosity (20), observe and try (50), discovery (20), calm close (10) | Facts correct or clearly pretend | all ages |
| Friendship / everyday | Situation (20), friction or newcomer (20), misstep (25), repair (25), shared moment (10) | Feelings shown through action | all ages |
| Humour | Normal (15), one silly premise (15), escalation ×3 (50), twist ending (20) | Joke is not at the expense of a group or a weakness | all ages |
| Bedtime | Evening (25), small wondering (40), settling with repetition (35) | Energy falls towards the end | preschool, class1-4 |
| Science fiction | World and one new thing (15), use of it (20), consequence (35), choice (20), aftermath (10) | Consistent technology | class1-4 and up |
| Realistic / coming of age | Status (15), pressure (20), wrong strategy (30), crisis (20), change (15) | Internal change | age11-14, age15-18 |

## 5. Boys, girls and reader interest

What the evidence supports:

- Girls report much more enjoyment of reading than boys in every PISA 2018 country [S7]. That is about amount of enjoyment, not about which story to give one child.
- A study of teenagers found boys more likely to read comics and newspapers, and essentially no gender gap for non-fiction books [S8, search snippet; PDF not readable with our tools].
- A study of text-based interest in German fifth graders found some gender-specific interests **and a large overlap** between boys and girls [S9, search snippet; publisher page blocked].
- Some small studies report clearer genre splits, for example boys preferring factual texts [S10]; others find the factors behind preferences similar for both [S11].

Conclusion [I]: differences are group averages with large overlap, and do not predict one child's taste. Therefore:

1. No separate structure, length, vocabulary or theme by gender.
2. `ChildWording` (boy / girl / neutral) changes only words such as pronouns.
3. Offer **optional interests** chosen by the buyer from a closed list (animals, space, sport, magic, mysteries, machines, nature, music, humour), any child may pick any. No default derived from gender.
4. The prompt never says "write a story for boys/girls".
5. Across a catalogue, vary who leads, who helps and who solves the problem.

## 6. Outline format

Research on long generation: writing a structured plan first and re-injecting plan and current state into each passage prompt improved human-judged coherence (+14 points) and relevance (+20) over direct generation [S12]. A more detailed outline with control that passages follow it improved plot coherence by a further 22.5 points on stories of several thousand words [S13]. Newer work tracks characters and objects as explicit state [S14, S15]. These used English and other models, so the gain for German on a local 12B to 27B model is untested [I].

Principle [I]: **code owns the state, the model only proposes.** The model returns JSON; C# validates and applies it.

```json
{
  "title": "Die silberne Spur",
  "language": "de", "ageGroup": "preschool", "genre": "nature",
  "targetWords": 300,
  "premise": "{name} will herausfinden, wer die glänzende Spur gemacht hat.",
  "theme": "Neugier",
  "characters": [
    {"id": "c1", "name": "{name}", "role": "hero", "want": "das Rätsel lösen", "traits": ["geduldig"], "fixed": ["trägt grüne Gummistiefel"]},
    {"id": "c2", "name": "die Schnecke", "role": "answer", "traits": ["langsam"]}
  ],
  "places": [{"id": "p1", "name": "Gartenweg", "fixed": ["nass vom Regen"]}],
  "objects": [{"id": "o1", "name": "Lupe", "owner": "c1", "place": "p1"}],
  "threads": [{"id": "t1", "question": "Wer hat die Spur gemacht?", "opensAt": "e1", "closesAt": "e4"}],
  "events": [
    {
      "id": "e1", "beat": "curiosity", "summary": "{name} findet die Spur.",
      "place": "p1", "present": ["c1"], "words": 30,
      "learns": [{"who": "c1", "fact": "f1"}],
      "changes": [],
      "art": "a child in green boots beside a silver trail"
    }
  ],
  "facts": [{"id": "f1", "text": "Auf dem Weg ist eine glänzende Spur.", "true": true}]
}
```

### 6.1 Tracking

| What | Record | Code check [I] |
|---|---|---|
| Who knows what, when | `facts` + `events[].learns`; knowledge of a character at event N = all `learns` up to N | A character may only use a fact already learned; a person present learns it, an absent one does not |
| Reader knowledge | Facts shown so far | Mystery: clues shown before the solution |
| Objects | owner, place, state; `changes: [{"object":"o1","owner":"c2"}]` | No use of an object that is elsewhere or destroyed |
| Places | fixed features; each event names one place and who is present | A move between places needs an event or transition sentence |
| Open threads | question, `opensAt`, `closesAt` | All threads closed before the end (age15-18 may mark one `leftOpen`) |
| Characters | fixed traits and names | Spelling identical; no new named character in a paragraph unless the outline has it |

Validate the outline **before** writing: unique ids, references exist, `closesAt` after `opensAt`, word sum within 10 % of target, paragraph length within the age limit. Invalid outline: retry once with the reason, then fail [I].

## 7. Prompting for local models

Current client [C]: `IAiClient.CompleteJsonAsync(instruction, data, schema)` on Ollama, JSON schema in `format`, `num_ctx` 16384, `num_predict` 8192, `temperature` 0, `think` false.

- Ollama enforces a JSON schema given in `format`; its documentation advises also putting the schema in the prompt [S16]. Known model-specific failures are listed in `replacement-model-research.md`, so validate every reply.
- Default context can be only 4k on smaller cards; keep setting `num_ctx` explicitly [S17].
- `temperature` 0 suits translation; for story prose the design should allow a higher value (start about 0.7) and keep 0 for state extraction and checks [I].

Steps [I]:

1. **Premise and cast** (one call): from age, language, genre, interests, size.
2. **Outline** (one call, or one per act for 64 pages): events following the genre beats, with facts, objects, threads.
3. **Validate** in C#.
4. **Paragraph** (one call per event; 1-3 paragraphs). Send only:
   - system: age rules, language, sentence limits, safety list, token rule ("write `{name}` literally");
   - title, premise, theme;
   - characters and place **present in this event**, with fixed traits;
   - what each present character knows now, and what must **not** be revealed yet;
   - relevant objects and open threads;
   - this event's summary and word target, the next event's summary in one line;
   - the previous 1-2 paragraphs verbatim, plus one-line summaries of earlier events.
   Reply schema: `{"paragraphs": ["..."], "newFacts": [], "changes": []}`.
5. **Check** each reply: length, sentence length, no unknown names, braces only as allowed tokens, language. Retry once with the concrete fault. Do not silently accept `newFacts` that contradict the outline.
6. **Update state** from the outline's `learns` and `changes` (the plan), not from the model's claims.
7. **Final review** call for contradictions, then human review.

Do not put forbidden secrets into the prompt when possible: omit them rather than say "do not mention X", because small models tend to leak what they are told to avoid [I]. Keep each prompt well under 16k tokens; with summaries it should stay near 2-3k [I].

Cost [I]: a 64 page age15-18 book is roughly 60 to 100 calls. The design should support cancellation and resume from saved outline and paragraphs.

## 8. Open points for design (slice 2)

1. Approve the genre list, interests list and avoid lists.
2. **Tokens in German**: three-way tokens need grammatical whole phrases, and "they" has no natural German equivalent for a neutral child. Decide: rephrase around pronouns using `{name}`, or offer neutral only in English. The writer prompt depends on this.
3. Tokens or finished story with a fixed placeholder: templates with wording tokens are the fragile part for a model; consider a separate pass by the existing template editing tools.
4. Which model writes German stories best is untested; compare on real outlines before choosing.
5. Genre is not stored today; it can go into `TAGS` without a format change.

## 9. Sources

Accessed 2027-01-01. "snippet" = only the search result text was read.

- S1 https://simpleonlinecounter.com/guides/childrens-book-word-counts (third-party survey of publisher pages; publisher pages not opened)
- S2 https://fluxie.de/home/blog/erstleser-buecher/ (commercial blog; sentence length from snippet); cited study https://www.pedocs.de/volltexte/2021/21667/pdf/Bruegelmann_Brinkmann_2021_Erstlesebuecher_und_Hefte.pdf (not read)
- S3 https://fleschindex.de/lesbarkeitsindex (snippet)
- S4 https://fair-text.com/lesbarkeitsindex-textanalyse-tool/ (snippet)
- S5 https://ubwp.buffalo.edu/history-of-cds/story-grammar-ala-stein-glenn-1979/ (snippet)
- S6 https://journeytokidlit.com/picture-book-plot-structure-step-by-step-breakdown/ (snippet)
- S7 https://www.oecd.org/en/publications/pisa-2018-results-volume-ii_b5fd1b8f-en/full-report/component-14.html (snippet)
- S8 https://discovery.ucl.ac.uk/id/eprint/10061478/3/Jerrim_Fiction_Paper_Nov_2018_With_Author_Names.pdf (snippet)
- S9 https://ila.onlinelibrary.wiley.com/doi/full/10.1002/rrq.420 (Lepper, Stang, McElvany 2022; snippet)
- S10 https://ojs.cumbria.ac.uk/index.php/step/article/view/373/494 (snippet)
- S11 https://fisherpub.sjf.edu/cgi/viewcontent.cgi?article=1207&context=education_ETD_masters (master's thesis, snippet)
- S12 https://arxiv.org/abs/2210.06774 (Re3, abstract)
- S13 https://arxiv.org/abs/2212.10077 (DOC, abstract)
- S14 https://arxiv.org/abs/2503.23512 (SCORE, snippet)
- S15 https://arxiv.org/pdf/2612.02922 (knowledge graphs for character persistence, snippet)
- S16 https://docs.ollama.com/capabilities/structured-outputs
- S17 https://docs.ollama.com/context-length

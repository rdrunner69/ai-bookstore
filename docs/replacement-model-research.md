# Local model for the name and pronoun swap job (#52)

Checked 2027-01-01. Nothing was downloaded or run. **[U]** = unverified.

**Checked in our code:** `OllamaAiClient` already sends `num_ctx = 16384`, `num_predict = 8192`, `think = false`, `temperature = 0` (installed Ollama: 0.40.26). The small default context therefore does not explain the `qwen3:14b` errors, unless a story exceeds 16k tokens.

## Recommendation

Start with `gemma4:12b`, and let code (not the model) do the text edits. This rests on fit and licence; no benchmark comparing these models on coreference was found.

| Candidate | Size and fit on 16 GB | Licence | German | Coreference |
|---|---|---|---|---|
| `gemma4:12b` (not installed) | Q4_K_M ~7.6 GB, QAT ~7.2 GB (third party); 32k should fit [U] | Apache 2.0 | 140+ languages claimed; little independent data | untested [U] |
| Qwen3.8-27B, Unsloth GGUF (challenger) | UD-Q3_K_XL 13.15 GB: use 16k. IQ3_S 12.04 GB: ~14.2 GiB at 32k (estimates) | Apache 2.0 | no German test found [U] | probably strongest, but heavily quantised [U] |
| `ministral-3:14b` | Q4_K_M 9.1 GB; 32k should fit [U] | Apache 2.0 | German listed | untested [U] |
| `gemma4:26b` (installed) | Q4 ~18 GB, QAT ~16 GB (third party): does not fit fully | Apache 2.0 | as 12B | likely better than 12B [U] |

`gpt-oss:20b` and `qwen3-coder:30b` were not researched. Qwen4-35B does not fit. The default `qwen3.8:27b` tag is likely too big (Unsloth Q4_K_M is 16.56 GB).

## Structured output

- Ollama accepts a JSON schema in `format`. Also put the schema in the prompt and validate every reply in code.
- Gemma 4 has had two bugs: `format` ignored with `think=false` (#15260), and not enforced with `think=true` when it answers without reasoning (#18774, reported on 0.35.1). Whether 0.40.26 fixes them is [U].
- For Gemma, start with `think=false`, confirm the schema is enforced, then compare with `think=true`.
- Check `ollama ps` shows 100% GPU.

## Split between code and model

1. Code: split the story into mentions and give every name and pronoun candidate an ID, e.g. `[17]he`.
2. Model: name the main character and aliases, then label each ID `protagonist`, `other` or `unsure`. Never ask for character offsets.
3. Code: replace names using word boundaries and the alias list, including `Anna's`, `Annas`, `Max'`.
4. Code: convert pronoun forms from a table, using part of speech and case (spaCy). German `ihr` and `sein` are ambiguous.
5. Review by a person: `unsure`, gendered nouns (`die Lehrerin`), agreement changes (singular "they").

Long stories: overlapping chunks, carrying a short character list forward.

Libraries: Maverick and maverick-coref-de are CC BY-NC-SA, so not for commercial use. Coreferee covers English and German; maintenance and licence [U]. fastcoref is English only [U]. For name detection, spaCy or GLiNER v2.1; check the model licence [U].

## Test plan: 5 hand-labelled stories

1. English, two same-gender characters in most scenes.
2. German, two women, many `sie`/`ihr` (including plural and formal `Sie`).
3. English dialogue with nicknames and a first-person narrator inside quotes.
4. German with genitives, name compounds and a gender swap.
5. A long German story (about 10k words) to test chunking.

Run each 3 times per model. Measure: main character correct (target 15/15), pronoun precision and recall per ID (targets at least 98% and 95%), share `unsure`, schema-valid replies (100%), old names left, wrong replacements and grammar errors, differences between runs, seconds per story, GPU/CPU split.

Models: `gemma4:12b`, `ministral-3:14b`, Qwen3.8 Q3 (these three need downloading), and `gemma4:26b` as reference. If the 12B misses the targets and Qwen meets them, switch to Qwen.

## Sources

- https://ollama.com/library/gemma4:12b · https://huggingface.co/google/gemma-4-12B-it
- Gemma sizes (third party): https://vdf.ai/blog/gemma-4-on-premises-deployment/ · https://www.compute-market.com/blog/gemma-4-local-hardware-guide-2026
- https://ollama.com/library/qwen3.8 · https://www.zxo.com/gguf/unsloth/qwen3-8-27b-gguf/
- https://ollama.com/library/ministral-3/tags · https://huggingface.co/mistralai/Ministral-3-14B-Instruct-2512
- https://docs.ollama.com/capabilities/structured-outputs · https://docs.ollama.com/context-length
- https://github.com/ollama/ollama/issues/15260 · https://github.com/ollama/ollama/issues/18774
- https://huggingface.co/urchade/gliner_multi-v2.1

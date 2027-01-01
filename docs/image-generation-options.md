# Local children's book illustration on Windows, RTX 4070 Ti SUPER (16 GB)

Issue #37. Checked 2026-12-31. Nothing was installed or tested. [U] = unverified (memory, third party or inference).

## Comparison

| | FLUX.2 [klein] 4B | FLUX.3 Image Klein (5.6B) | Qwen-Image-Edit-2511 |
|---|---|---|---|
| Runtime | ComfyUI or stable-diffusion.cpp | same | same ([U] for 2511 on sd.cpp) |
| Model download | ~16 GB (transformer 7.75 + encoder 8.04 + VAE 0.17) | ~11 GB (INT8 5.83 + encoder 4.86 + VAE 0.34) | ~22.5 GB (Q4_K_M 12.84 + FP8 encoder 9.38 + VAE 0.25) |
| VRAM | ~13 GB (model card); ComfyUI docs say 8.4 GB | from 8 GB with INT8 (vendor) | ~13-16 GB with encoder offload [U] |
| Licence | Apache 2.0 | FLUX Kommunity License (custom) | Apache 2.0 |
| Consistency tool | multi-reference editing | up to 10 reference images | reference editing |

## Licences for selling PDF or printed books

- FLUX.2 klein 4B: https://www.apache.org/licenses/LICENSE-2.0 . Model card: "Open weights available for commercial use under the Apache 2.0 license." https://huggingface.co/black-forest-labs/FLUX.2-klein-4B (the 9B is non-commercial).
- Qwen-Image-Edit-2511: card metadata says `apache-2.0`: https://huggingface.co/Qwen/Qwen-Image-Edit-2511
- FLUX.3 Image Klein: https://huggingface.co/black-forest-labs/flux-3-image-klein/blob/main/LICENSE.md . Gated, NOT READ. The vendor says free commercial use below a revenue cap.
- That Apache 2.0 places no claim on generated images is our reading [U], not legal advice.

## Selling on Amazon KDP

- AI-generated cover and interior images must be disclosed: https://kdp.amazon.com/en_US/help/topic/G200672390
- Purely AI-generated images may get no US copyright protection [U].
- Print needs 300 DPI (8.5x8.5 in with bleed is about 2588x2625 px [U]), so plan an upscaling step.

## Calling from .NET

- ComfyUI, local HTTP: `POST /upload/image`, `POST /prompt`, `/ws` for progress, `/view`. https://docs.comfy.org/development/comfyui-server/comms_routes
- stable-diffusion.cpp: single `sd-server` binary, no Python; API may change. https://github.com/leejet/stable-diffusion.cpp

## Character consistency (proposed, untested)

1. Make one character sheet per character and have a person approve it.
2. Pass the sheet as a reference on every page; do not chain page to page.
3. Keep fixed character and style text; store seed and workflow per page.
4. Review every page. No option guarantees identical characters.

## Recommendation

**FLUX.2 [klein] 4B on ComfyUI**: Apache 2.0 with no revenue cap, fits 16 GB, generation and reference editing in one model. Keep it behind the `IImageGenerator` seam.

Before committing: run a 12-page, two-character test on all three and compare consistency, time per page and print quality.

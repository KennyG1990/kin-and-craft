# Batch 98 — **`58` Regional Styles (`andesite-maple` & `limestone-purpleheart`), `850` Recipes, `Arch Living 51` & `250` Live Home Modules (`1,063` Modules)**

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 98 — 58 Regional Styles (Andesite-Maple & Limestone-Purpleheart) & Arch Living 50+ Milestone (1,063 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Milestone Totals after Batch 98:** **`1,063` modules** across `36` categories (`+4`, `+396` net above RC7 baseline `667`), **`850` recipes** (`721` level + `129` uneven, `+3` — **`850` Recipes Milestone!**), **`58` regional + `9/9` survival = `67` total house styles**, **`236` fronts**, **`1,229,825` verified Vintage Story block codes**, **`Arch living = 51` (`50+` Milestone!)**, **`Arch upper landing = 9`**, **ALL-TIME RECORD `250` distinct home modules picked across `288` live autonomous homes (most frequent main room dropped to `1.9` per village!)**

## Architectural Motivation

1. **Introduce Two Bold New Primary Wood-Shingle Regional Palettes (`56 -> 58` Regional / `67` Total Styles, `236` Fronts):** Pairs cool highland blue-gray andesite masonry with primary honey-gold `maple` shingles (`styles/andesite-maple.json`, first primary maple-shingle regional style!) and bright ivory limestone ashlar with deep burgundy `purpleheart` timber & shingles (`styles/limestone-purpleheart.json`).
2. **Cross `50+` Live `Architect.cs` Living Halls (`49 -> 51`), Reach `9` Upper Landings & Lift `basement` / `hearth` to `12`:** Adds an atomic north-gabled stone vaulted hearth hall (`living/vaulted-hearth-hall`), an east-gabled half-timbered inglenook hall (`hearth/gable-inglenook-hall`), a north-gabled zero-rug upper solar study landing (`stairs/north-solar-landing`), and a pillared subterranean wine-ageing undercroft (`basement/stone-wine-vault`).

## Styles Added (`+2` -> `58` Regional / `67` Total)

| Style | Stone Base / Walls | Timber / Roof | Fronts |
|---|---|---|---|
| `andesite-maple` | Cool highland blue-gray andesite ashlar & drystone | Golden maple timber framing & primary **maple wood shingles** | `4` |
| `limestone-purpleheart` | Pale ivory limestone ashlar & cream daub | Deep burgundy purpleheart timber & primary **purpleheart shingles** | `4` |

## Modules Added (`+4` -> `1,063`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `living/vaulted-hearth-hall` | `living` | `7×9`, `underfoot stone`, `edge stone`, `roof gable north 7`, 4 doors | **`Arch living (50)`** — atomic dressed-stone regional living hall with side masonry chimney, twin oak trestle tables, bookcase, crock & chests (`Builder.Can` buildable today!). |
| `hearth/gable-inglenook-hall` | `hearth` | `7×7`, `underfoot stone`, `roof gable east 7`, `all\|ground`, 4 doors | **`Arch living (51)`** — atomic east-gabled timber inglenook hall completing hip/north/east inglenook roof coverage (`hearth 12`, `Builder.Can` buildable today!). |
| `stairs/north-solar-landing` | `stairs` | `7×7`, `roof gable north 7`, `all\|upper`, `stairs down south must` | **`Arch upper landing (9)`** — bright north-gabled zero-rug upper solar study landing with stairwell rail, desk, chair, bookcase & chest (`Builder.Can` buildable today!). |
| `basement/stone-wine-vault` | `basement` | `11×9`, `high 3`, `edge stone`, `underfoot stone`, `all\|under` | Pillared subterranean wine-ageing vault lined with seasoned oak casks, clay amphorae, lantern-lit tasting table, oak stool & chests (`basement 12`). |

## Recipes Added (`+3` -> `850`)

- `Vaulted hearth hall manor for four` (`recipes/home.txt`, **buildable today!**)
- `Two-storey inglenook manor with north solar landing` (`recipes/levels.txt`, 7-room two-storey manor, **buildable today!**)
- `House over a vaulted stone wine cellar` (`recipes/basement.txt`)

## Polish & Verification Evidence

- **Polish Fix Verified:** Paired ground-floor support chambers underneath upper bedrooms in `Two-storey inglenook manor with north solar landing` (`stone-gable-stair` + `gable-inglenook-hall` + `alcove-double-chamber` + `corner-single-chamber` below `north-solar-landing` + matching upper chambers), passing `116/116` builder buildable today (`0` stuck).
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks, `0` local drive paths.
- **58-Style Targeted Gates (`level,looks,around,builder`):**
  - `PASS 1,063` modules in `36` categories and `58` styles; **`PASS 1,229,825` verified block codes (`236` fronts!)**.
  - `Vaulted hearth hall manor for four`: `PASS 116/116` level, `PASS 174` looks, **`PASS 116/116` builder (`1/1` buildable today, `0` stuck!)**.
  - `Two-storey inglenook manor with north solar landing`: `PASS 116/116` level, `PASS 174` looks, **`PASS 116/116` builder (`1/1` buildable today, `0` stuck!)**.
  - `House over a vaulted stone wine cellar`: `PASS 116/116` level, `PASS 174` looks, `58/58` builder (`0` stuck).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 721` level, `PASS 129` uneven (`850` recipes), `PASS 7,017` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, most frequent main room `1.9`/village, **ALL-TIME RECORD `250` distinct home modules in `288` live homes!**), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch98-58-styles-arch50-sheet.png` across both `andesite-maple` and `limestone-purpleheart` — striking blue-gray andesite & honey-gold maple vs ivory limestone & deep burgundy purpleheart contrast, seamless cruciform & two-storey roofs, and four-pillar wine cellar vaults.

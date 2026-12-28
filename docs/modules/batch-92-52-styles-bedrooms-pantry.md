# Batch 92 — `52` Regional Styles (`chalk-thatch` & `travertine-fireclay`), `6/6/6` Survival & `7/7/7` Regional Bedrooms + Pantry 6 (`1,039` Modules)

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 92 — 52 Regional Styles (Chalk-Thatch & Travertine-Fireclay), 6/6/6 Survival & 7/7/7 Regional Bedrooms + Pantry 6 (1,039 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Milestone Totals after Batch 92:** **`1,039` modules** across `36` categories (`+4`), **`828` recipes** (`701` level + `127` uneven, `+3`, **ALL `3/3` buildable today!**), **`52` regional + `9/9` survival = `61` total house styles** (`+2`), **`212` fronts**, **`1,106,943` verified Vintage Story block codes**, **live 16-village autonomous home diversity surged `237 -> 244` distinct modules (+7 in one batch!!)**

## Architectural Motivation

1. **52 Regional Medieval Styles (`61` Total Styles, `212` Fronts, `1,106,943` Block Codes):** Adds two iconic vernaculars filling under-represented rock/roof slots: `chalk-thatch` (whitewashed English chalk-downs ashlar, oak timber & thick golden thatch) and `travertine-fireclay` (sun-washed creamy travertine ashlar, baldcypress joinery & amber-gold `fireclay` tiles — lifting `travertine` and `fireclay` to `2` styles each).
2. **Perfect `6/6/6` `Handwork.Can` Survival Bedrooms, `7/7/7` Regional Bedrooms & `Wish.Pantry 6`:** Adds `bedroom/east-single-croft`, `bedroom/hip-double-croft`, `bedroom/hip-triple-croft`, and `storage/hip-stone-pantry` — ALL 4 modules are live-AI-eligible atomic rooms and **100% buildable today (`Builder.Can`)**, driving a massive `+7` leap in autonomous village home diversity (`237 -> 244` modules in `288` homes, dropping between-village shape repeats `23 -> 18` with `0` home repeats!).

## House Styles Added (`+2` -> `52` Regional / `61` Total)

| Style | Title | Primary Palette | Fronts (4 each) |
|---|---|---|---|
| `chalk-thatch` | White chalkstone and golden thatch | White `chalk`/`limestone`/`sandstone`/`granite` ashlar & lime plaster, `oak`/`walnut` timber, `thatch`/`agedthatch` roofs | `white chalk and thatch`, `cotswold half-timber`, `pale chalk ashlar`, `aged oak gable` |
| `travertine-fireclay` | Sunlit travertine and amber fireclay | Creamy `travertine`/`limestone`/`sandstone`/`chalk` ashlar, `baldcypress`/`acacia` timber, `fireclay`/`tanclay`/`orangeclay` tiles | `sunlit travertine and fireclay`, `abbey plaster upper`, `amber hillside daub`, `cypress cloister frame` |

## Modules Added (`+4` -> `1,039`, ALL `4/4` Live Autonomous Home Modules!)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `bedroom/east-single-croft` | `bedroom` | `7×5`, `roof gable east 5`, `all\|any` | **Live `Handwork.Can` 1-bed (`6`) & Regional 1-bed (`7`)**, pure hand-worked east-gable single sleeping wing with 4 clear doorways (`Builder.Can` buildable today). |
| `bedroom/hip-double-croft` | `bedroom` | `7×5`, `roof hip 5`, `all\|any` | **Live `Handwork.Can` 2-bed (`6`) & Regional 2-bed (`7`)**, pure hand-worked hipped 2-bed sleeping wing (`Builder.Can` buildable today). |
| `bedroom/hip-triple-croft` | `bedroom` | `7×7`, `roof hip 7`, `all\|any` | **Live `Handwork.Can` 3-bed (`6`) & Regional 3-bed (`7`)**, pure hand-worked hipped 3-bed family chamber (`Builder.Can` buildable today). |
| `storage/hip-stone-pantry` | `storage` | `7×5`, `underfoot stone`, `edge stone`, `roof hip 5`, `all\|any` | **Live `Wish.Pantry (6)`**, zero `Material.Spare`, cool stone-walled hipped pantry & buttery with oak cask, clay crock, twin chests & wall shelves (`Builder.Can` buildable today). |

## Recipes Added (`+3` -> `828`, ALL `3/3` Buildable Today!)

- `Hipped croft family homestead with stone pantry` (`recipes/home.txt`, **buildable today!**)
- `East-gable survival homestead for four` (`recipes/home.txt`, **buildable today!**)
- `Hipped double-croft cottage for four` (`recipes/home.txt`, **buildable today!**)

## Polish & Verification Evidence

- **Polish Fixes Verified Before Shipping:** Verified the exact `Roof.cs` junction law — `roof hip` wings attach cleanly to the gable ends of gabled halls (`square-hearth-croft` east/west ends, `gable-long-croft` north end) rather than sloped eaves or other hipped halls, achieving `0` roof gutters across all 52 styles and 212 fronts.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **52-Style Targeted Gate (`level,land,looks,around,builder`):**
  - `PASS 1,039` modules in `36` categories and `52` styles; **`PASS 1,106,943` verified VS block codes (`212` fronts!)**
  - `PASS 312` level buildings, `PASS 468` looks, **`PASS 312/312` builder (`0` stuck, ALL `3/3` recipes buildable today!)**.
- **`--making` (All `9/9` Survival Styles):** `14,742` cases (`1,638` × 9 styles) PASS, balanced selection `89–124 / 1000` across all 9 `"land": true` styles.
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 701` level, `PASS 127` uneven, `PASS 5,927` bare, `PASS 480` village buildings (**`0` twins in `6,960` pairs**, `0` cross-village home shape repeats, **`244` distinct home modules picked across `288` live autonomous homes (+7!)**), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch92-52-styles-bedrooms-pantry-sheet.png` across `chalk-thatch` and `travertine-fireclay` — snow-white chalkstone & golden straw thatch homesteads alongside creamy sunlit travertine & amber fireclay tile cottages with crisp gutter-free hip/gable roofs.

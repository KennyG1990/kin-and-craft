# Batch 99 — **Pre-Century Four-Mod Variety Quartet: `Arch Stairs 20`, `Arch Upper Landing 10`, Hillside Ropewalk & Shipwright Shophouse (`1,067` Modules)**

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 99 — Pre-Century Four-Mod Variety Quartet: Arch Stairs 20, Upper Landing 10, Hillside Ropewalk & Shipwright Shophouse (1,067 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Milestone Totals after Batch 99:** **`1,067` modules** across `36` categories (`+4`, **`+400` net above RC7 baseline `667`!!**), **`853` recipes** (`723` level + `130` uneven, `+3`), **`58` regional + `9/9` survival = `67` total house styles**, **`236` fronts**, **`1,229,825` verified Vintage Story block codes**, **`Arch stairs = 20` Milestone**, **`Arch upper landing = 10` Milestone**, **`250` distinct live home modules!**

## Architectural Motivation

1. **Cross `+400` Net Modules Above RC7 & Reach Twin Two-Storey `Architect.cs` Milestones (`Arch stairs 20`, `Arch upper landing 10`):** Adds a dressed-stone north-gabled stair hall (`stairs/stone-north-stair`) and the library's first dressed-stone hipped zero-rug upper loft landing (`stairs/stone-loft-landing`) — both `Builder.Can` buildable today!
2. **Deepen RopeWerks Uneven-Terrain Workshops & Horizons Street Townhouses:** Adds a steep-slope RopeWerks terraced cordage workshop (`hillside/terraced-ropemakers-walk`, `hillside 13`, `ropemaker 15`) and a two-storey glazed Horizons & Hulls shipwright street shophouse (`loft/shipwright-shophouse`, `loft 13`, `Builder.Can` buildable today!).

## Modules Added (`+4` -> `1,067`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `stairs/stone-north-stair` | `stairs` | `7×7`, `underfoot stone`, `edge stone`, `roof gable north 7`, `all\|ground` | **`Arch stairs (20)`** — dressed-stone north-south gabled stair hall climbing cleanly to any upper landing, zero `Spare` (`Builder.Can` buildable today!). |
| `stairs/stone-loft-landing` | `stairs` | `7×7`, `edge stone`, `roof hip 7`, `all\|upper`, `stairs down south must` | **`Arch upper landing (10)`** — first dressed-stone hipped zero-rug upper landing with stairwell balustrade, study desk, bookcase & chest (`Builder.Can` buildable today!). |
| `hillside/terraced-ropemakers-walk` | `hillside` | `9×9`, `high 7`, `roof gable north 9`, `trades ropemaker`, `steep-slope` | RopeWerks two-level steep-slope cordage workshop: stone lower hemp & pine-tar vault connected by interior stairs to an upper timber rope-twisting ridge gallery (`hillside 13`, `ropemaker 15`). |
| `loft/shipwright-shophouse` | `loft` | `7×11`, `high 7`, `roof gable north 7`, `trades carpenter ropemaker` | Horizons & Hulls two-storey glazed bow-window shipwright street shophouse with model displays, stacked spars, worktable, hearth & bright two-bed chartmaker's loft above (`loft 13`, **`Builder.Can` buildable today!**). |

## Recipes Added (`+3` -> `853`)

- `Two-storey stone manor with hipped loft landing` (`recipes/levels.txt`, 7-room two-storey manor, **buildable today!**)
- `Stepped hillside ropewalk` (`recipes/hillside.txt`, `land=steep-slope`)
- `Horizons shipwright street shophouse` (`recipes/home.txt`, **buildable today!**)

## Polish & Verification Evidence

- **First-Try Zero-Error Pass:** Every single module and recipe compiled and passed all 58-style gates and cross-library `--one` on the very first run (`0` failures!).
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks, `0` local drive paths.
- **58-Style Targeted Gates (`level,land,looks,around,builder`):**
  - `PASS 1,067` modules in `36` categories and `58` styles; `PASS 1,229,825` verified block codes (`236` fronts).
  - `Two-storey stone manor with hipped loft landing`: `PASS 116/116` level, `PASS 174` looks, **`PASS 116/116` builder (`1/1` buildable today, `0` stuck!)**.
  - `Stepped hillside ropewalk`: `PASS 116/116` uneven (`steep-slope`), `58/58` builder (`0` stuck).
  - `Horizons shipwright street shophouse`: `PASS 116/116` level, `PASS 174` looks, **`PASS 116/116` builder (`1/1` buildable today, `0` stuck!)**.
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 723` level, `PASS 130` uneven (`853` recipes), `PASS 7,075` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, `1.9` main room / village, **`250` distinct home modules in `288` live homes**), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch99-pre-century-quartet-sheet.png` across `andesite-maple`, `limestone-purpleheart`, `suevite-copper`, and `chert-oak` — stately stone hipped upper manor, steep-slope copper-roofed ropewalk terraced cleanly into the ridge, and sunlit glazed bow-window shipwright shophouse.

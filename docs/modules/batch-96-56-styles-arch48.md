# Batch 96 — `56` Regional Styles (`chert-oak` & `conglomerate-birch`), `Arch living 48` & `247` Live Home Modules (`1,055` Modules)

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 96 — 56 Regional Styles (Chert-Oak & Conglomerate-Birch) & Live Arch 48 / Thin Categories Quartet (1,055 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Library Totals after Batch 96:** **`1,055` modules** across `36` categories (`+4`, `+388` net above RC7 baseline `667`), **`843` recipes** (`714` level + `129` uneven, `+3`), **`56` regional + `9/9` survival = `65` total house styles**, **`228` fronts**, **`1,188,812` verified Vintage Story block codes**, **ALL-TIME RECORD `247` distinct home modules picked across `288` live autonomous homes in `16` villages!**

## Architectural Motivation

1. **Expand Regional Wood-Shingle Vernaculars (`54 -> 56` Regional / `65` Total Styles, `228` Fronts):** Introduces `styles/chert-oak.json` (first primary `oak`-shingle regional style paired with warm brown chert ashlar) and `styles/conglomerate-birch.json` (doubling pale `birch`-shingle roofs over dappled conglomerate masonry).
2. **Lift Thin Categories (`antechamber 11`, `attic 11`, `dining 11`, `glasshouse 11`) & Live Autonomous Homes (`Arch living 48`, `247` Live Home Modules):** Adds an atomic hipped cloak vestibule, a timber feast hall (`bed: 0`, buildable today!), a hipped one-bed scholar's attic study (`buildable today!`), and an irrigated monastic winter herb conservatory (`25` irrigated crop/garden modules).

## Styles Added (`+2` -> `56` Regional / `65` Total)

| Style | Stone Base / Walls | Timber / Roof | Fronts |
|---|---|---|---|
| `chert-oak` | Warm brown chert cobblestone, drystone & ashlar | Oak timber framing & primary **oak wood shingles** | `4` |
| `conglomerate-birch` | Dappled pebbled conglomerate cobblestone & ashlar | Birch timber framing & pale **birch wood shingles** | `4` |

## Modules Added (`+4` -> `1,055`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `antechamber/hip-cloak-porch` | `antechamber` | `5×5`, `roof hip 5`, `all\|ground`, 3 doors | Compact hipped entry cloak-porch with coat rack, seat bench & hearth-wood chest (`Builder.Can` buildable today!). |
| `dining/timber-feast-hall` | `dining` | `9×7`, `roof gable east 7`, `all\|ground`, 4 doors | **`Arch living (48)`** — atomic zero-bed timber-framed medieval dining & hearth hall with roaring hearth, long oak feast table, dresser & tableware (`Builder.Can` buildable today!). |
| `attic/hip-scholar-loft` | `attic` | `7×7`, `roof hip 7`, `all\|upper`, `stairs down south must` | One-bed scholar's study attic under a hipped roof with twin bookcases, writing desk, chair, potted herb, clothes chest & stairwell rail (`Builder.Can` buildable today!). |
| `glasshouse/abbey-winter-conservatory` | `glasshouse` | `9×7`, `roof gable east 7`, `trades gardener`, 2 doors | Irrigated medieval monastic winter herb conservatory with stone dwarf walls, leaded glass roof, water channel & medicinal herb beds (`28/28` `fields` PASS!). |

## Recipes Added (`+3` -> `843`)

- `Timber feast hall manor with hipped cloak porch` (`recipes/home.txt`, **buildable today!**)
- `House with a hipped scholar attic` (`recipes/levels.txt`, **buildable today!**)
- `Abbey winter herb conservatory` (`recipes/glasshouse.txt`, irrigated `fields` PASS!)

## Polish & Verification Evidence

- **Polish Fix Verified:** Resolved stairwell/desk diagonal pinch in `attic/hip-scholar-loft` rows 4–5 (`#.f..k#` / `#jta.d#`), giving every free tile clean orthogonal reachability across all 56 styles.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks, `0` local drive paths.
- **56-Style Targeted Gates (`level,looks,around,builder,fields`):**
  - `PASS 1,055` modules in `36` categories and `56` styles; `PASS 1,188,812` verified block codes (`228` fronts).
  - `Timber feast hall manor with hipped cloak porch`: `PASS 112/112` level, `PASS 168` looks, **`PASS 112/112` builder (`0` stuck, `1/1` buildable today!)**.
  - `House with a hipped scholar attic`: `PASS 110/110` level, `PASS 165` looks, **`PASS 110/110` builder (`0` stuck, `1/1` buildable today!)**.
  - `Abbey winter herb conservatory`: `PASS 112/112` level, **`PASS 28/28` `fields` (irrigated)**, `PASS 168` looks, **`56/56` builder (`0` stuck)**.
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 714` level, `PASS 129` uneven, `PASS 6,551` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, **ALL-TIME RECORD `247` distinct home modules picked across `288` live autonomous homes!**), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch96-56-styles-arch48-sheet.png` across both `chert-oak` and `conglomerate-birch` — crisp dark chert/oak vs bright dappled conglomerate/birch contrast, gutter-free gable/hip junctions, clear scholar loft circulation, and sunlit irrigated conservatory.

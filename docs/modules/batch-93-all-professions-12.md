# Batch 93 — **ALL `17/17` Kin & Craft Professions `>= 12` Milestone (`1,043` Modules, `832` Recipes, ALL `4/4` Buildable Today!)**

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 93 — ALL 17/17 Kin & Craft Professions >= 12 Milestone! (Butcher, Tailor, Tanner & Woodcutter — 1,043 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Milestone Totals after Batch 93:** **`1,043` modules** across `36` categories (`+4`), **`832` recipes** (`705` level + `127` uneven, `+4`, **ALL `4/4` buildable today!**), **`52` regional + `9/9` survival = `61` total house styles**, **`212` fronts**, **`1,106,943` verified Vintage Story block codes**, **ALL `17/17` Kin & Craft professions now `>= 12` dedicated medieval workshops!**

## Architectural Motivation

1. **Complete `>= 12` Profession Floor Across ALL `17/17` Kin & Craft Professions:** Lifts all four remaining professions below 12 (`butcher: 10 -> 12`, `tailor: 10 -> 12`, `tanner: 10 -> 12`, `woodcutter: 11 -> 12`) in one medieval craft quartet (`ropemaker: 13`, `guard: 15`, `gardener: 19` ... `carpenter: 40`).
2. **100% Live `Builder.Can` Usability:** All 4 workshops and all 4 recipes require zero unlearned builder parts (`414/414` builder PASS, `0` stuck, **ALL `4/4` buildable today!**).

## Modules Added (`+4` -> `1,043`, ALL `4/4` Buildable Today!)

| Module | Category | Footprint / Specs | Role & Profession Lift |
|---|---|---|---|
| `workshop/tallow-chandler-butchery` | `workshop` | `9×7`, `underfoot stone`, `edge stone`, `roof hip 7`, `trades butcher tanner` | Fireproof hipped stone butcher & tallow-rendering house with corner hearth, 3 oak barrels, chopping benches, hide crate, cleaver racks & twin chests (`butcher 11`, `tanner 11`). |
| `workshop/banner-embroiderers-hall` | `workshop` | `9×7`, `roof gable east 7`, `trades tailor` | Sunlit east-gabled medieval heraldic banner-maker & embroiderer's guild workshop with twin cloth mannequins, folded wool bolts, trim display case, cutting benches, dye barrels & guild chests (`tailor 11`). |
| `workshop/parchment-vellum-tannery` | `workshop` | `7×7`, `underfoot stone`, `roof hip 7`, `trades tanner tailor` | Hipped stone-floored abbey vellum & parchment-maker's workshop with 3 lime-soaking barrels, scraping/ruling benches, charter bookcase, tool racks & finished vellum chests (**`tanner 12`**, **`tailor 12`**!). |
| `workshop/stave-splitters-yard` | `workshop` | `9×7`, `underfoot stone`, `roof hip 7`, `trades woodcutter butcher` | Hipped stone-floored timber stave-splitter & game-larder house with stacked hardwood logs (`TTT`), split staves (`''`), riving/dressing benches, oak brine barrels, axe racks & tool chests (**`woodcutter 12`**, **`butcher 12`**!). |

## Recipes Added (`+4` -> `832`, ALL `4/4` Buildable Today!)

- `Stone butcher and tallow chandlery` (`recipes/workshop-trades.txt`, **buildable today!**)
- `Heraldic banner and embroiderer's hall` (`recipes/workshop-trades.txt`, **buildable today!**)
- `Abbey vellum and parchment tannery` (`recipes/workshop-trades.txt`, **buildable today!**)
- `Timber stave splitter and game house` (`recipes/workshop-trades.txt`, **buildable today!**)

## Polish & Verification Evidence

- **Polish Fix Verified Before Shipping:** Shifted the north-east tallow barrel 1 tile east (`%vF...BB%`) in `workshop/tallow-chandler-butchery` to clear the door-2 pocket between hearth and chopping table — all 52 styles passed with `0` errors.
- **Profession Floor Audit:** `PROFESSIONS_TOTAL: 17`, `UNDER_12: []` (`butcher: 12`, `tailor: 12`, `tanner: 12`, `woodcutter: 12`, `ropemaker: 13`, ...).
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **52-Style Targeted Gate (`level,land,looks,around,builder`):**
  - `PASS 1,043` modules in `36` categories and `52` styles; `PASS 1,106,943` block codes (`212` fronts).
  - `PASS 414` level buildings, `PASS 621` looks, **`PASS 414/414` builder (`0` stuck, ALL `4/4` recipes buildable today!)**.
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 705` level, `PASS 127` uneven, `PASS 5,927` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, `242` distinct home modules), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch93-all-professions-12-sheet.png` across `granite-copper`, `travertine-fireclay`, `shale-brownclay`, and `chalk-thatch` — crisp hipped & gabled medieval guild workshops with clean chimneys, windows, mannequins, logs, barrels, and clear walkways.

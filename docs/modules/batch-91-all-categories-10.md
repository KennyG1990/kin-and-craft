# Batch 91 — **ALL `35/35` Dynamic Categories `>= 10` Milestone (`1,035` Modules, `825` Recipes!)**

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 91 — ALL 35/35 Dynamic Categories >= 10 Milestone! (Spiral 10, Balcony 10 — 1,035 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Milestone Totals after Batch 91:** **`1,035` modules** across `36` categories (`+5`), **`825` recipes** (`698` level + `127` uneven, `+4`), **`50` regional + `9/9` survival = `59` total house styles**, **`204` fronts**, **`1,066,202` verified Vintage Story block codes**, **`0` twins AND `0` near-twins in `6,960` within-village pairs!**

## Architectural Motivation

1. **Complete `>= 10` Category Floor Across ALL `35/35` Dynamic Categories:** Lifts the final two dynamic categories below 10 (`spiral: 9 -> 10` and `balcony: 6 -> 10`), leaving every single non-hardcoded category in Kin & Craft at `>= 10` modules (`secret: 9` sits at its exact `9/9` C#-registered set in `Passages.cs`).
2. **Medieval Cloister Arcades, Glazed Sky-Bridges & Timber Corner Turrets:** Adds a half-timbered two-storey corner spiral turret (`spiral/timber-corner-spiral`, **`Arch stairs 18`**), a full masonry abbey cloister arcade pair (`balcony/stone-cloister-walk` & `balcony/stone-cloister-corner`), a sunlit glazed upper sky-bridge (`balcony/glazed-sky-bridge`), and a roofed timber garden walkway (`balcony/timber-garden-walk`).

## Modules Added (`+5` -> `1,035`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `spiral/timber-corner-spiral` | `spiral` | `5×5`, `high 8`, `roof hip 5`, `connects stairs`, `underfoot stone` | **Live `Arch stairs (18)`** (**`spiral 10`**), half-timbered two-storey corner stair turret winding around a stout debarked oak newel post with casement windows and warm lanterns. |
| `balcony/stone-cloister-walk` | `balcony` | `4×9`, `connects walk`, `sides open`, `edge stone`, `underfoot stone`, `roof lean-to west 4` | Masonry monastic cloister arcade with carved stone piers, low timber rails, flagstone paving, twin oak benches and warm wall sconces (`balcony 7`). |
| `balcony/stone-cloister-corner` | `balcony` | `5×5`, `high 7`, `roof hip 5`, `connects walk`, `edge stone`, `underfoot stone` | Tall hipped masonry cloister corner pavilion turning two stone abbey walks around a courtyard, lit by lancet windows on both levels (`balcony 8`). |
| `balcony/glazed-sky-bridge` | `balcony` | `5×7`, `over 3`, `roof gable north 5`, `all\|upper`, `connects hallway` | Sunlit enclosed medieval upper gallery bridge spanning a village cart lane with continuous 3-pane glazed windows on both flanks and warm wall sconces (`balcony 9`). |
| `balcony/timber-garden-walk` | `balcony` | `5×7`, `sides open`, `roof gable north 5`, `all\|ground`, `connects walk` | Roofed medieval timber garden walkway joining two village buildings across a yard with flagstone floor, timber posts, rails, resting bench & potted herb (**`balcony 10`**!). |

## Recipes Added (`+4` -> `825`)

- `Timber corner turret stair house` (`recipes/spiral.txt`)
- `Stone abbey cloister quadrangle` (`recipes/hall.txt`)
- `Two houses with a glazed sky-bridge` (`recipes/levels.txt`)
- `Two houses with a timber garden walk` (`recipes/balcony.txt`)

## Polish & Verification Evidence

- **First-Try Zero-Error Pass:** All 5 modules and 4 recipes (including the 11-module `Stone abbey cloister quadrangle`) compiled and passed every 50-style gate on the very first run (`0` edits required).
- **Category Floor Verification:** `36` total categories — **`35/35` dynamic categories `>= 10`** (`balcony: 10`, `spiral: 10`; only `secret: 9` matches its fixed 9-entry `Passages.cs` registry).
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **50-Style Targeted Gate (`level,land,looks,around,builder`):**
  - `PASS 1,035` modules in `36` categories and `50` styles; `PASS 1,066,202` block codes (`204` fronts).
  - `PASS 400` level buildings, `PASS 318` balconies/verandas, `PASS 600` looks, `0` stuck builder pieces (`196/200` + `100/100` builder).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 698` level, `PASS 127` uneven, `PASS 5,699` bare, `PASS 480` village buildings (**`0` twins AND `0` near-twins across `6,960` within-village pairs**, `0` cross-village home shape repeats), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch91-all-categories-10-sheet.png` across `granite-copper`, `shale-brownclay`, `claystone-brownclay`, and `sandstone-copper` — sweeping 11-module stone abbey quadrangle, crisp glazed sky-bridge spanning a street lane, open garden walkway between house and hearth kitchen, and half-timbered corner turret stair.

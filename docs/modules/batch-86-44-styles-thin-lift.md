# Batch 86 — `44` Regional Styles (`aged-ashlar-thatch`, `brick-copper`) & Thinnest Categories Lift (`1,014` Modules, `806` Recipes)

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 86 — 44 Regional Styles (Aged Ashlar & Hanseatic Brick-Copper) + Thinnest Categories Lift (1,014 Modules, 806 Recipes)` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 86:** **`1,014` modules** across 36 categories (`+4`), **`806` recipes** (`+4`, `2/4` buildable today), **`44` regional + `9/9` survival = `53` total house styles** (`+2`), **`180` fronts**, **`943,082` verified VS block codes**!

## Architectural Motivation

1. **Two Distinct European Medieval Traditions (`44` Regional / `53` Total Styles):** Adds `aged-ashlar-thatch` (time-worn pastoral abbey-shire villages in `agedstonebricks`/`crackedstonebricks` under deep golden thatch) and `brick-copper` (prosperous Hanseatic merchant port-burghs in fired red clay brick with pale limestone quoins beneath patinated verdigris-copper roofs) — pushing verified block codes to **`943,082`**.
2. **Lift Four of the Thinnest Remaining Categories:** Raises `spiral` (`7 -> 8`, **`Arch stairs -> 16`**), `attic` (`7 -> 8`), `dining` (`8 -> 9`, **`Arch living -> 42`**), and `glasshouse` (`9 -> 10`).

## House Styles Added (`+2` -> `44` Regional / `53` Total)

| Style | Title | Primary Palette | Fronts (4 each) |
|---|---|---|---|
| `aged-ashlar-thatch` | Weathered aged ashlar and golden thatch | `agedstonebricks`/`crackedstonebricks` (`limestone`/`sandstone`/`claystone`/`conglomerate`), `oak`/`maple` timber, `thatch`/`agedthatch` roofs | `aged abbey ashlar`, `cracked stone croft`, `warm daub half-timber`, `golden oak gable` |
| `brick-copper` | Hanseatic kiln-brick and verdigris copper | `claybricks-uneven-four-running` / `brickcourse-four-running` (`red`/`orange`/`tan`/`brown`), `limestone`/`chalk` quoins, `copper`/`redclay` roofs | `hanseatic red brick`, `brick and oak frame`, `whitewashed brick gable`, `limestone-quoin brick` |

## Modules Added (`+4` -> `1,014`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `spiral/timber-wall-stair` | `spiral` | `7×3`, `high 7`, `roof gable north 7`, `connects stairs` | **Live `Arch stairs (16)`**, compact timber-framed straight gable-wall staircase leaving adjacent rooms unobstructed (`spiral 8`). |
| `attic/hip-twin-attic` | `attic` | `7×7`, `high 1`, `roof hip 7`, `all\|upper` | Twin-bed hipped attic chamber directly over any stair hall (`stairs down south`), with desk, bookcase, chest & balustrade; zero `Spare` (`Builder.Can` buildable today). |
| `dining/hearth-banquet-hall` | `dining` | `9×7`, `roof gable north 9`, 4 doors (`N/E/S/W`) | **Live `Arch living (42)`**, `bed: 0`, zero `Spare`, completing all 3 roof forms (`hip`, `gable east`, `gable north`) for `9×7` medieval dining halls (`Builder.Can` buildable today). |
| `glasshouse/terrace-glasshouse` | `glasshouse` | `9×9`, `room greenhouse`, `covered`, `trades gardener`, 3 doors | Square east-gabled abbey conservatory with 4 irrigated beds (greens, roots, berries, sunflowers), north lily watering pool & 3-door stone crossing (`glasshouse 10`). |

## Recipes Added (`+4` -> `806`)

- `Timber house with stairs in its gable` (`recipes/spiral.txt`)
- `House with a twin hipped attic` (`recipes/levels.txt`, **buildable today!**)
- `Banquet hall family manor` (`recipes/home.txt`, **buildable today!**)
- `Terrace abbey glasshouse` (`recipes/glasshouse.txt`)

## Polish & Verification Evidence

- **Polish fixed before shipping:** Unblocked stairwell exit in `attic/hip-twin-attic` (relocated bookcase `k` to `(5,3)`), set `roof gable north 7` on `spiral/timber-wall-stair`, aligned `Timber house with stairs in its gable` with offset-door `parlour`/`couple-bedroom`, and attached 5-wide wings cleanly to the eaves of `hearth-banquet-hall` in `Banquet hall family manor`.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **44-Style Targeted Gate (`level,land,looks,around,builder,fields`):**
  - `PASS 1,014` modules in `36` categories and `44` styles; `PASS 943,082` block codes (`180` fronts)
  - `PASS 350` level, `PASS 22/22` `fields` (irrigated glasshouse), `PASS 525` looks, `0` stuck builder pieces (`2/4` recipes buildable today: `Banquet hall family manor` & `House with a twin hipped attic`).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 681` level, `PASS 125` uneven, `PASS 4,751` bare, `PASS 480` village buildings (`0` twins & only `2` near-twins in `6,960` pairs, `1.9` max main room, `0` cross-village home shape repeats), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch86-44-styles-thin-lift-sheet.png` across `aged-ashlar-thatch` and `brick-copper` — crisp Hanseatic brick-and-copper cross-gables, cozy twin hipped attic, sunlit stepped glasshouse beds & weathered golden-thatch gable-stair cottage.

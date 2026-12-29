# Batch 84 — `42` Regional Styles (Mossy Abbey & Lichen Shingle) + `Arch` Stairs/Landing, Scriptorium Crypt & Beacon Post

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 84 — 42 Regional Styles (Mossy Abbey & Lichen Shingle) + Arch Stairs/Landing, Crypt & Beacon Post (1,006 Modules)` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 84:** **`1,006` modules** across 36 categories (`+4`), **`799` recipes** (`+3`, **`2/3` buildable today!**), **`42` regional + `9/9` survival = `51` total house styles** (`+2`), **`172` fronts**, **`897,235` verified VS block codes**!

## Architectural Motivation

1. **Ancient Weathered-Stone Regional Vernaculars (`42` Regional / `51` Total Styles):** Introduces two brand-new Vintage Story weathered-stone traditions using vanilla mossy & lichen-crusted masonry (`mossystonebricks-*`, `mossycobblestone-*`, `lichenstonebricks-*`, `lichencobblestone-*`) — giving highland cloister villages and misty alpine passes an unmistakable lived-in medieval patina distinct from freshly dressed ashlar.
2. **Expand Live Two-Storey `Architect.cs` Cores + Underground & Roadside Pools:** Lifts `Arch stairs` (`14 -> 15`) with an east-gabled stone stair hall, lifts zero-rug `Arch upper landing` (`6 -> 7`) with a hipped study landing, expands `basement` (`10 -> 11`) with a four-piered abbey scriptorium crypt, and adds a narrow buildable-today Atlas Core stone watchpost.

## House Styles Added (`+2` -> `42` Regional / `51` Total)

| Style | Title | Primary Palette | Fronts (4 each) |
|---|---|---|---|
| `mossy-ashlar-slate` | Mossy abbey ashlar and weathered slate | `mossystonebricks`/`mossycobblestone` (`granite`/`slate`/`andesite`/`basalt`), `oak`/`walnut`/`aged` beams, `slate`/`sod`/`agedthatch` roofs | `mossy abbey ashlar`, `mossy cobble croft`, `mossy daub half-timber`, `weathered abbey timber` |
| `lichen-shingle` | Lichen stone and alpine wood shakes | `lichenstonebricks`/`lichencobblestone` (`andesite`/`peridotite`/`phyllite`/`granite`), `larch`/`pine`/`birch` timber & wood-shingle roofs | `lichen ashlar`, `highland lichen cobble`, `alpine timber frame`, `shingled larch boards` |

## Modules Added (`+4` -> `1,006`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `stairs/stone-east-stair` | `stairs` | `7×7`, `underfoot stone`, `edge stone`, `roof gable east 7` | **Live `Arch stairs (15)`**, zero `Spare`, east-west gabled stone stair hall climbing cleanly to any upper landing (`Builder.Can` buildable today). |
| `stairs/hip-study-landing` | `stairs` | `7×7`, `roof hip 7`, `all\|upper` | **Live `Arch upper landing (7)`**, zero `Spare` (no rug/pot), hipped study landing with balustrade, desk, bookcase & chest (`Builder.Can` buildable today). |
| `basement/abbey-scriptorium-crypt` | `basement` | `11×9`, `all\|under`, `edge stone`, `high 3` | Four-piered vaulted stone archive crypt with central lantern-lit writing table, twin scribe chairs, charter bookcases, vessels & archive chests. |
| `outpost/atlas-beacon-post` | `outpost` | `7×9`, `roof gable north 7`, `trades guard builder` | Narrow Atlas Core stone roadside watchpost with corner hearth, map bench, charter bookcase, waystone display case, 3 wall weapon racks & guard chests (`Builder.Can` buildable today). |

## Recipes Added (`+3` -> `799`)

- `Two-storey stone-east scholar manor` (`recipes/home.txt`, 7-room two-storey 7-person manor — **buildable today!**)
- `House over an abbey scriptorium crypt` (`recipes/basement.txt`)
- `Atlas Core stone beacon watchpost` (`recipes/outpost.txt`, **buildable today!**)

## Polish & Verification Evidence

- **Polish fixed before shipping:** Fixed 1-character row width typo in `abbey-scriptorium-crypt` `map1`, and relocated the hearth to corner `(1,1)` in `outpost/atlas-beacon-post` to eliminate a diagonal table/crate pinch and open full orthogonal access to the north bookcase across all 42 styles.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **42-Style Targeted Gate (`level,land,looks,around,builder`):**
  - `PASS 1006 modules in 36 categories and 42 styles can be read`
  - `PASS 897235 block codes of the styles are in the 13875 blocks of the game` (`172` fronts)
  - `PASS 252` level, `PASS 378` looks, **`168/168` builder finished (`0` stuck, `0` too high without a ladder, `2/3` recipes buildable today: `Atlas Core stone beacon watchpost` & `Two-storey stone-east scholar manor`!)**
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 674` level, `PASS 125` uneven, `PASS 4,493` bare, `PASS 480` village buildings (`0` twins & only `2` near-twins in `6,960` pairs, `1.9` max main room, `0` cross-village home shape repeats, `240` home modules), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch84-42-styles-weathered-sheet.png` across both brand-new weathered stone styles (`mossy-ashlar-slate` & `lichen-shingle`) — dramatic highland abbey vs. alpine shingle contrast, gutter-free hip/gable two-storey cutaways, and warmly illuminated four-piered mossy scriptorium crypt.

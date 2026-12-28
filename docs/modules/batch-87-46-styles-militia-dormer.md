# Batch 87 — `46` Regional Styles (`chert-redclay`, `basalt-slate`) + 3-Bed Attic Dormer, Stone Lobby, `Dining 10` & Militia Guardhouse

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 87 — 46 Regional Styles (Chert-Redclay & Basalt-Slate) + 3-Bed Attic Dormer, Stone Lobby, Dining 10 & Militia Guardhouse (1,018 Modules)` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 87:** **`1,018` modules** across 36 categories (`+4`), **`809` recipes** (`+3`, **`2/3` buildable today!**), **`46` regional + `9/9` survival = `55` total house styles** (`+2`), **`188` fronts**, **`984,152` verified VS block codes**!

## Architectural Motivation

1. **Stark Regional Climate Contrast (`46` Regional / `55` Total Styles):** Adds `chert-redclay` (Provençal sun-warmed pale flint chert ashlar & terracotta redclay tiles) alongside `basalt-slate` (brooding northern volcanic black basalt ashlar with pale birch trim & dark blue-black slate roofs) — bringing the library to **`984,152` verified block codes** and cutting near-twin pairs to just **`1` in `6,960`**!
2. **Lift Thin Categories & Add First 3-Bed Attic Dormer:** Brings `antechamber` (`9 -> 10`), `dining` (`9 -> 10`, **`Arch living -> 43`**), `attic` (`8 -> 9` with the library's first `9×7` 3-bed attic dormer loft), and `defence` (`18 -> 19` with a buildable-today hipped stone militia guardhouse).

## House Styles Added (`+2` -> `46` Regional / `55` Total)

| Style | Title | Primary Palette | Fronts (4 each) |
|---|---|---|---|
| `chert-redclay` | Flint chert ashlar and terracotta tile | Pale `chert`/`limestone`/`chalk`/`sandstone` ashlar & drystone, `maple`/`walnut` timber, `redclay`/`orangeclay` tiles | `flint chert ashlar`, `bastide drystone`, `sunlit ochre half-timber`, `limewashed hill house` |
| `basalt-slate` | Highland black basalt and blue slate | Dark volcanic `basalt`/`andesite`/`slate`/`shale` ashlar, pale `birch`/`pine` timber, `slate`/`blackclay`/`grayclay` roofs | `basalt keep ashlar`, `sea-cliff drystone`, `pale birch half-timber`, `nordic plank crown` |

## Modules Added (`+4` -> `1,018`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `antechamber/stone-gate-vestibule` | `antechamber` | `5×7`, `connects lobby`, `underfoot stone`, `edge stone`, `roof gable north 5` | Stone-walled medieval entrance vestibule with boot benches, cloak chests, wall shelves & 4 doorways; zero `Spare`, `Builder.Can` buildable today (`antechamber 10`). |
| `dining/stone-feast-hall` | `dining` | `7×7`, `underfoot stone`, `edge stone`, `roof gable east 7`, 4 doors | **Live `Arch living (43)`**, `bed: 0`, zero `Spare`, stone-walled hearth-and-feast hall (`dining 10`, `Builder.Can` buildable today). |
| `attic/broad-dormer-loft` | `attic` | `9×7`, `high 1`, `roof gable east 7`, `all\|upper` | Library's **first 3-bed attic dormitory** under east-west rafters, with 3 separated beds, twin bookcases, desk, chest & E/W gable doors; zero `Spare` (`attic 9`). |
| `defence/militia-guardhouse` | `defence` | `9×9`, `high 4`, `roof hip 9`, `trades guard`, `edge stone` | Buildable-today hipped stone town militia barracks housing 3 guard bunks, north hearth, mess/watch desks, 3 weapon racks, chests & hanging chandelier (`defence 19`). |

## Recipes Added (`+3` -> `809`)

- `Stone feast hall manor with gate vestibule` (`recipes/home.txt`, **buildable today!**)
- `Two-storey stone-feast manor with broad dormer` (`recipes/levels.txt`)
- `Medieval stone militia guardhouse` (`recipes/defence.txt`, **buildable today!**)

## Polish & Verification Evidence

- **Polish fixed before shipping:** Placed NE guard bunks flush against the east wall (`bb` at `(6..7,1)`), shifted rack to `)@7,4` (with east window `o@8,3`) and moved vessel to `v@(3,1)` in `defence/militia-guardhouse` for 100% orthogonal access; aligned `Stone feast hall manor with gate vestibule` with north-gable `nook-single-chamber` on `a.1` and `7`-wide `corner-single-chamber` on `a.2` for gutter-free rooflines across all 46 styles.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **46-Style Targeted Gate (`level,land,looks,around,builder`):**
  - `PASS 1,018` modules in `36` categories and `46` styles; `PASS 984,152` block codes (`188` fronts)
  - `PASS 274` level, `PASS 411` looks, **`188/274` builder (`0` stuck, `2/3` recipes buildable today: `Medieval stone militia guardhouse` & `Stone feast hall manor with gate vestibule`!)**
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 684` level, `PASS 125` uneven, `PASS 5,013` bare, `PASS 480` village buildings (**`0` twins & ONLY `1` near-twin in `6,960` within-village pairs**, `1.9` max main room, **`0` cross-village home shape repeats**), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch87-46-styles-militia-dormer-sheet.png` across `chert-redclay` and `basalt-slate` — striking Provençal terracotta vs. highland basalt-and-birch contrast, gutter-free cross-gables, and crisp 3-bed broad dormer loft cutaway.

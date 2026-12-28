# Batch 81 — Thin Categories Lift II (`attic`, `dining`, `hearth`, `antechamber`) & `Arch living = 40`

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 81 — Thin Categories Lift II (Attic, Dining, Hearth, Antechamber) & Arch Living 40 (994 Modules)` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 81:** **994 modules** across 36 categories (`+4`), **789 recipes** (`+3`), **40 regional + 9/9 survival = 49 house styles**, **164 fronts**, **856,176 verified VS block codes**, **`Arch living (bed:0) = 40`**.

## Architectural Motivation

1. **Lift four of the thinnest architectural categories:** Raises `attic` (`6 -> 7`), `dining` (`7 -> 8`), `antechamber` (`8 -> 9`), and `hearth` (`9 -> 10`) with strictly atomic, combinable medieval rooms.
2. **Reach `40` live `Architect.cs` `bed: 0` living halls:** Both `dining/guild-feast-hall` and `hearth/inglenook-cottage-hall` carry zero `Material.Spare`, `bed: 0`, full four-way doorway ports, and `Builder.Can` buildable-today materials.
3. **Zero-`Spare` medieval cloakroom vestibule (`connects lobby`):** Unlike existing `antechamber/shoe-room` (which uses a rug/pot), `antechamber/timber-cloak-vestibule` is 100% `Builder.Can` buildable today with stone flagging, boot benches, cloak chests, coat shelves, and 4 doors.

## Modules Added (`+4` -> `994`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `dining/guild-feast-hall` | `dining` | `9×7`, `roof gable east 7`, 4 doors (`N/E/S/W`) | **Live `Architect.cs` living hall (`39`)**, `bed: 0`, zero `Spare`, side hearth chimney + 6-seat feast table + chests & bookcase (`Builder.Can` buildable today). |
| `hearth/inglenook-cottage-hall` | `hearth` | `7×7`, `underfoot stone`, `roof hip 7`, 4 doors | **Live `Architect.cs` living hall (`40`)**, `bed: 0`, zero `Spare`, stone-flagged inglenook hearth corner + fireside table & seats + chests (`Builder.Can` buildable today). |
| `attic/north-gable-dormer` | `attic` | `7×7`, `high 1`, `roof gable north 7`, `all\|upper` | Twin-bed north-gable attic sleeping chamber (`1=north, 2=south`) with writing desk, bookshelves & chest; zero `Spare`. |
| `antechamber/timber-cloak-vestibule` | `antechamber` | `7×5`, `connects lobby`, `underfoot stone`, `roof gable east 5`, 4 doors | Stone-flagged medieval entrance cloakroom with boot benches, chests, coat shelves & lanterns; zero `Spare`, `Builder.Can` buildable today. |

## Recipes Added (`+3` -> `789`)

- `Guild feast hall manor with cloak vestibule` (`recipes/home.txt`, **buildable today!**)
- `Inglenook hearth hall family cottage` (`recipes/home.txt`, **buildable today!**)
- `Two-storey inglenook manor with north-gable attic` (`recipes/levels.txt`)

## Polish & Verification Evidence

- **Polish fixed before shipping:** Cleared orthogonal chairs around `F@(1,1)` in `hearth/inglenook-cottage-hall` so villagers access the firepit from both `(2,1)` and `(1,2)`, and switched the room to `underfoot stone` so it qualifies cleanly for `Arch living (bed:0) = 40`.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **40-Style Targeted Gate (`level,land,looks,around,builder`):** `PASS 238` level, `PASS 357` looks, `0` stuck builder pieces (`164/238` finished, `0 another order of work`), **`2/3` recipes buildable today** (`Guild feast hall manor with cloak vestibule`, `Inglenook hearth hall family cottage`; 3rd only needs `ladder` for 2nd storey).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 666` level, `PASS 123` uneven, `PASS 4199` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, `234` home modules), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch81-thin-categories-arch40-sheet.png` across `claystone-brownclay`, `sandstone-copper`, and `travertine-orangeclay` — gutter-free gable/hip junctions, crisp twin north-gable attic dormers, and bright stone-flagged inglenook & cloakroom interiors.

# Batch 59 — Live Atomic Residential Pools II & 2 Medieval Regional Styles (`granite-maple`, `chert-acacia`)

- **Project 66 Draft:** `[MODULES] Batch 59 — Live Atomic Residential Pools II & 2 Medieval Regional Styles (granite-maple & chert-acacia)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, **100% atomic combinable rooms** (zero pre-baked whole houses), zero `Material.Spare` traps, **Polish-Test-Push-First** standard.

## Added Medieval Regional House Styles (`+2`, Regional Styles: `24`, Total Styles: `33`, Fronts: `100`)

| Style | Vernacular Palette | 4 Distinct Fronts |
|---|---|---|
| `styles/granite-maple.json` | Speckled granite ashlar, warm tan daub, honey-golden maple timber & maple/redclay/tanclay roofs | `granite and maple`, `maple half-timber` (`frame [3,4]`), `speckled ashlar`, `honey maple boards` |
| `styles/chert-acacia.json` | Buff-brown chert masonry, ochre-golden daub, warm acacia timber & acacia/tanclay/brownclay roofs | `chert and acacia`, `acacia half-timber` (`frame [3,4]`), `buff chert ashlar`, `mesa lime plaster` |

## Added Atomic Live-Builder Rooms (`+4`, Library Total: `906`, Recipes: `710`)

| Module | Live Pool Impact | Footprint & Atomic Design |
|---|---|---|
| `bedroom/l-wing-single-croft` | `Handwork.Can` 1-bed `2 -> 3` | `5×7`, `all\|any`, `roof gable north 5`, 4 doorway ports, pure hand-worked blocks — joins any survival or regional hearth hall or passage on either storey |
| `bedroom/long-triple-croft` | `Handwork.Can` 3-bed `2 -> 3` | `9×5`, `all\|any`, `roof gable east 5`, 4 doorway ports, 3 accessible beds, pure hand-worked blocks — long sleeping wing for growing survival & regional families |
| `storage/household-buttery` | Live `Architect.cs` `Wish.Pantry` | `5×5`, `all\|any`, `roof gable north 5`, `chest: 2`, `bed: 0`, `fire: 0`, zero `Material.Spare` — ale cask, crock, provision chests & wall shelves |
| `hall/sunlit-gallery-passage` | Furnished `Architect.cs` `all\|any` hallway | `7×5`, `all\|any`, `connects hallway`, `roof gable east 5`, 4 doorway ports, wide garden windows, twin benches, bookshelf & potted herbs, zero `Material.Spare` |

## Added Recipes (`+2`, `recipes/home.txt`)
1. `Long-wing survival croft for four` (`hearth-hall-croft` + `l-wing-single-croft` + `long-triple-croft`, `people=4 private=yes`)
2. `Sunlit gallery manor house with buttery` (`stone-hearth-hall` + `sunlit-gallery-passage` + `long-triple-croft` + `l-wing-single-croft` + `household-buttery`, `people=4 private=yes`)

## Polish-Test-First Verification Evidence
- **Live Pool Audit (`audit_live_rooms.py`):** Confirmed `Handwork.Can` 1-bed `2 -> 3` (`l-wing-single-croft`), `Handwork.Can` 3-bed `2 -> 3` (`long-triple-croft`), `storage/household-buttery` live in `Architect.cs` `Wish.Pantry`, `hall/sunlit-gallery-passage` live in `Architect.cs` `all|any` hallways; `0` residential leaks.
- **Targeted Gate (`modules.exe --only "..." --do level,looks,around,builder --threads 6`):**
  - `PASS 906 modules in 36 categories and 24 styles can be read` (**`516,713` block codes**, **`100` fronts** verified)
  - `PASS 96 buildings from 2 recipes, in 24 styles and four directions, pass the check` (`PASS 144 looks`)
  - **`PASS the builder of today can finish 96 of 96 buildings that need only parts it knows. 0 are too high without a ladder, and 0 that chance made need another order of work`**
  - **`NOTE 2 of 2 recipes can be built today:`** `Long-wing survival croft for four`, `Sunlit gallery manor house with buttery`.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 595 level + 115 uneven + 2046 bare + 480 variety (0 twins, main room frequency down to 1.9) + every module used`.
- **Live Survival Builder Gate (`modules.exe --making --threads 6`):**
  - **100% PASS** across all 9 survival styles (`9 × 1,260 = 11,340` cases, balanced style distribution `89–124 / 1,000`, zero failures).
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `granite-maple` and `chert-acacia` (`batch59-atomic-styles-sheet.png`) — crisp cross-gable valleys, zero roof gutters, clear interiors and circulation.

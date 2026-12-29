# Batch 14 — Specialized Artisan Guilds: Bookbindery, Chandlery, Cartwright Yard & Village Archive

- **Branch / Base:** `gemini/modules` (after Batch 13 `6195cd6`)
- **Project 66 Spec:** [Batch 14 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358522492)
- **Theme:** Expand late-village specialized artisan shops and civic charter registries using 100% vanilla Vintage Story block roles (`shared.json`), seamlessly linking to earlier `farm/apiary-house` and `workshop/wheelwright` modules.
- **Architecture guide:** [artisan-guilds.md](../architecture/artisan-guilds.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `bookbindery` | `workshop` | 7×9×3 | `ground` | `gable north 7` | N, S, W, E doors | Parchment and bookbinding shop with standing screw press (`/`), cloth/parchment bolt (`u`), twin binding tables (`ta`), glue hearth (`CF`), two-tier bookshelves (`k`), display stands (`Y`), and storage chests; buildable today. |
| `chandlery` | `workshop` | 7×9×3 | `ground` | `gable north 7` | N, S, W, E doors | Stone-floored beeswax & tallow candlemaker with melting hearth (`CF`), wax barrels (`B`), crocks (`v`), wax press (`/`), central dipping post (`f`), and lantern-lit front counter (`,@3,5 ,@4,5` atop `tt`); links seamlessly to Batch 11 `farm/apiary-house`; buildable today. |
| `cartwright-yard` | `workshop` | 9×9×4 | `ground` | `gable north 9` | wide N cart gate, W & E doors | Open-sided (`sides open`) timber wagon assembly bay matching `workshop/wheelwright`'s exact 9-wide footprint and `###11####` wide cart port edge-to-edge, with seasoned beams (`T`), planks (`'`), tool racks (`(`/`)`), workbenches, and open south arcade; buildable today. |
| `village-archive` | `community` | 9×11×4 | `ground` | `gable north 9` | S door, shut N fire door, W & E doors | Fireproof stone (`edge stone`, `underfoot stone`) civic charter and ledger registry with two-tier bookshelves (`k` at `y0` & `y1`), dual 3-wide scholar reading tables, charter display stands (`Y`), tall clerestory windows, overhead beams (`T@y3`), and twin hanging chandeliers (`@`); buildable today. |

## Recipes Added (`recipes/workshop-trades.txt`, `recipes/community.txt`)

- `Bookbindery` (`bookbindery`)
- `Beeswax chandlery` (`chandlery`)
- `Apiary and beeswax chandlery` (`chandlery` + `apiary-house`)
- `Wainwright's hall and yard` (`wheelwright` + `cartwright-yard`, `trade=carpenter`)
- `Village archive` (`village-archive`)
- `Village archive and bookbindery` (`village-archive` + `bookbindery`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Bookbindery|Beeswax chandlery|Apiary and beeswax chandlery|Wainwright's hall and yard|Village archive|Village archive and bookbindery" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 737 modules in 36 categories, 193,879 block codes valid
  - **PASS** 94/94 level buildings (6 recipes × 8 styles × 4 turns), 6/6 on gentle slope, gully, and cliff
  - **PASS** 141/141 procedural `Look` variants, 165/165 balconies/verandas, 176 wrong + 20 broken-building rejections
  - **PASS** Live builder rehearsal: **4 of 6 recipes buildable today** (`Beeswax chandlery`, `Bookbindery`, `Village archive`, `Wainwright's hall and yard`; 66/78 today + 12 ladder-assisted + 8/8 above-ground for `Apiary and beeswax chandlery`)
- Visually inspected `batch14-artisans-sheet.png` across `timber-stone`, `thatch-cobble`, `log-shingle`, `dressed-stone`, and `brick-tile` (continuous roofline on both `Apiary and beeswax chandlery` and `Wainwright's hall and yard`, crisp two-storey archive stone facade, clean interiors).

## After-Action Note

- **Routine:** Leaving a full wall-to-wall cross-aisle (`2.....4`) in narrow 7-wide workshops (`bookbindery`) prevents benches from pinching off side pockets, and keeping the cell directly in front of wall tool racks (`)@7,4`) clear of chairs (`a`) keeps every rack accessible.

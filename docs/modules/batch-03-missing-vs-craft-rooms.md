# Batch 03 — Missing Vintage Story Craft Rooms: Casting Room, Cooperage, Brewhouse & Apothecary

- **Branch / Base:** `gemini/modules` (after Batch 02 `68ed0d5`)
- **Project 66 Spec:** [Batch 03 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358490386)
- **Theme:** Fill missing craft & village rooms defined in `villagerrooms.json` (`castingroom`, `presshouse`/`barrelroom`) or central to Vintage Story survival & Edge & Sinew medicine (cooperage, apothecary stillroom).
- **Architecture guide:** [craft-halls-and-stillrooms.md](../architecture/craft-halls-and-stillrooms.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `casting-room` | `workshop` | 7×9×3 | `ground` | `gable north 7` | 4 centered doors | Stone walls & floor, charcoal piles (`▪`), hearth + chimney, 4 ingot molds (`m`), quench barrel, worktable, **0 anvils** (matches `castingroom` in `villagerrooms.json`). |
| `cooperage` | `workshop` | 7×9×3 | `ground` | `gable north 7` | 4 centered doors | Stone floor, steaming hearth + chimney, oak stave logs (`T`), split boards (`'`), 4 finished barrels, hooping bench, 2 tool racks (`(`). |
| `brewhouse` | `workshop` | 7×11×3 | `ground` | `gable north 7` | 4 centered doors | Stone walls & floor, mash hearth + chimney, grain vessels, fruit press (`/`), 6 barrels, tasting table, crate, pairs cleanly over `cellar-way` + `cold-cellar` + `barrel-cellar`. |
| `apothecary` | `community` | 7×9×3 | `ground` | `gable north 7` | 4 centered doors | Herbalist stillroom & field clinic: decoction hearth, codex bookshelves, herb planters (`j`), wall herb shelves, prep tables, shop display counters (`Y`); connects cleanly to `infirmary` and `herb-garden`. |

## Recipes Added (`recipes/workshop-trades.txt`, `recipes/community.txt`)

- `Casting room` and `Foundry with casting room` (`smithy` + `casting-room`)
- `Cooperage` and `Cooper's house` (`cooperage` + `hearth-room` + `couple-bedroom`)
- `Brewhouse` and `Brewhouse with barrel cellar` (`cellar-way` + `cold-cellar` + `barrel-cellar` + `brewhouse`)
- `Apothecary` and `Apothecary and herb garden` (`infirmary` + `apothecary` + `herb-garden`)

## Lessons & Reconciled Fixes

- **Head-height wall shelves (`y=1`):** Shelves (`E`/`W`) and racks (`(`/`)`) at `y=1` block villagers (who need 2 blocks of headroom) from standing in the cell directly beneath them. Always hang `y=1` shelves/racks over occupied `y=0` furniture (`B`, `v`, `K`, `c`, `d`), with an open `.` cell in front!
- **Roof-width hierarchy:** Joining a 7-wide `apothecary` into a 9-wide `infirmary` requires the narrower module's gable end to run into the wider module's side (`a=apothecary 1 to h.2`), never the reverse.
- **Cellar stairs:** `barrel-cellar` has door ports only, so pair it behind `cold-cellar` off `cellar-way`.

## Verification & Visual Inspection

- `modules.exe --only "Casting room|Foundry with casting|Cooperage|Cooper's house|Brewhouse|Apothecary" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 124/124 buildings (8 recipes × 8 styles × 4 turns), 0 bedroom walk-throughs
  - **PASS** 186/186 procedural `Look` variations, balconies/verandas, 176 wrong examples + damage checks
  - **PASS** Live builder rehearsal for all above-ground recipes without digging (`Apothecary`, `Brewhouse`, `Casting room`, `Cooper's house`, `Cooperage`)
  - **Slope fit:** 8/8 on gentle slope, steep slope, gully, and cliff
- Visually inspected `batch03-craft-rooms-sheet.png`.

# Batch 11 — Agricultural, Orchard & Conservatory Variety: Apiary, Cider Press, Threshing Barn & Herb Glasshouse

- **Branch / Base:** `gemini/modules` (after Batch 10 `437126c`)
- **Project 66 Spec:** [Batch 11 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358522338)
- **Theme:** Expand rural beekeeping, orchard pressing, stone tithe-barn threshing, and botanical glasshouse modules using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [orchards-and-conservatories.md](../architecture/orchards-and-conservatories.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `herb-conservatory` | `glasshouse` | 9×9×4 | `ground` | `cap glass north 0-8,0-8 3` | N & S shut doors | Square greenhouse (`room greenhouse`, `trades gardener`) wrapping 4 herb/flower/greens/berry soil beds around a central lily watering basin (`w` + `◌`), with potting table (`t`) and seed chest (`d`); joins cleanly behind `apothecary`. |
| `apiary-house` | `farm` | 7×7×3 | `ground` | `gable north 7` | `1=door north shut` | Open-sided (`sides open`) timber bee pavilion sheltering 6 straw skeps (`*`) beside front flowers (`l`) and a dry north extraction bay with honey press (`/`), sealed crocks (`v`), chest (`d`), wax barrel (`B`), and south-facing wall shelf (`S`). |
| `orchard-press-house` | `farm` | 9×9×3 | `ground` | `gable north 9` | wide S cart door, N/E/W doors | Stone-walled (`edge stone`) village cider hall with twin central fruit presses (`/`), stacked fruit crates (`K`), cider barrels (`B`), crocks (`v`), and bottling table (`ta`). |
| `threshing-barn` | `farm` | 9×13×5 | `ground` | `gable north 9` | wide W & E cart gates, N/S doors | Stone tithe & threshing barn (`underfoot stone`, `edge stone`) with opposite wide cart gates so wagons drive straight across the threshing floor between tall hay bays (`y`), grain crates (`K`), crocks (`v`), and barrels (`B`) under tie beams (`T@y4`). |

## Recipes Added (`recipes/glasshouse.txt`, `recipes/farm.txt`)

- `Herb conservatory` (`herb-conservatory`)
- `Apothecary with herb conservatory` (`herb-conservatory` + `apothecary`)
- `Beemaster's apiary house` (`apiary-house`)
- `Orchard press house` (`orchard-press-house`)
- `Stone threshing barn` (`threshing-barn`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Herb conservatory|Apothecary with herb conservatory|Beemaster's apiary house|Orchard press house|Stone threshing barn" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 725 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 buildings (5 recipes × 8 styles × 4 turns), **5/5** on gentle slope, steep slope, gully, and cliff
  - **PASS** 120/120 procedural `Look` variants, 158/158 balconies/verandas, 176 wrong examples + 12 broken-building rejections
  - **PASS** Live builder rehearsal: **32/32** buildable today (`Orchard press house`, `Stone threshing barn`), plus **24/24** above-ground completion across `Herb conservatory`, `Apothecary with herb conservatory`, and `Beemaster's apiary house` once gardening/soil/water roles are learned
- Visually inspected `batch11-agriculture-sheet.png`.

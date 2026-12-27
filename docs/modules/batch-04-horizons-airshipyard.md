# Batch 04 — Horizons & Hulls Airshipyard: Balloon Hall, Rigging Store, Propeller Shop & Mooring Tower

- **Branch / Base:** `gemini/modules` (after Batch 03 `d8697b9`)
- **Project 66 Spec:** [Batch 04 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358490681)
- **Theme:** Complete the **Horizons & Hulls** airshipyard & sky-port district using 100% vanilla Vintage Story block roles (`shared.json`), giving villages a full tall envelope-sewing hall, rope/canvas rigging store, propeller & spar carving shop, and a 16-block-high cantilevered sky-berth mooring tower.
- **Architecture guide:** [airship-yards.md](../architecture/airship-yards.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `balloon-hall` | `workshop` | 9×11×5 | `ground` | `gable north 9` | `wide` north & south, east/west doors | Tall clerestory sail & envelope sewing hall with overhead log tie beams (`T@y4`), twin hanging chandeliers (`@@y3`), stacked cloth bolts (`u`), sewing benches, crates, and chests (`trades weaver`). |
| `rigging-store` | `workshop` | 7×7×3 | `any` | `gable north 7` | 4 centered doors | Compact rope, canvas, and tar-barrel store (`trades ropemaker`) with upper wall racks (`(`/`)`) and shelves (`E`/`W`) hung strictly over ground-level furniture. |
| `propeller-shop` | `workshop` | 7×9×3 | `ground` | `gable north 7` | `wide` south, north/east/west doors | Stone-floored carving shop (`trades carpenter`) with seasoned log blanks (`T`), laminated boards (`'`), central carving tables, display bench (`Y`), racks, and tool shelves. |
| `mooring-tower` | `tower` | 11×11×21 | `ground` | flat cantilevered sky deck (`y=15–16`) | `1=path south`, `2=berth south` | Timber-and-stone sky-dock tower with central trunk mast (`υ`) rising to a beacon lantern at `y=20`, winding stairs to a 16-high cantilevered plank deck with corner lanterns and a 3-wide south airship berth (`2=berth south`). Breaks up exterior faces with floor bands (`=`) and windows (`o`) to satisfy `Bare.Check` (`#590`). |

## Recipes Added (`recipes/workshop-trades.txt`, `recipes/tower.txt`)

- `Balloon sewing hall` (`balloon-hall`, `trade=weaver`)
- `Airship rigging yard` (`balloon-hall` + `rigging-store` + `propeller-shop`, `trade=carpenter`)
- `Propeller and sail shop` (`propeller-shop` + `rigging-store`, `trade=carpenter`)
- `Airship mooring tower` (`mooring-tower`, closed railing)
- `Airship mooring tower open for a berth` (`mooring-tower`, `out a.2` opening the 3-wide sky berth)

## Lessons & Reconciled Fixes

- **Stairwell railings on sky decks (`Skies.Check` `#591`):** Every walkable block on `map16` adjacent to an interior stair cutout must be fenced right against the cutout edge (`x=4` beside the cutout at `x=3`). Leaving a 1-block gap inside the stairwell rail creates 2- and 3-block drops and fails both `level` and `Skies.Check`.
- **Tower ground-floor circulation:** Around a 3×3 central stair pillar inside a 5×5 ground chamber, the loop corridor is 1 block wide, so keep all four corners open and place storage (`c` facing east) at the north dead-end `(3,0,3)` beside the stair base.

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Balloon sewing|Airship rigging|Propeller and sail|Airship mooring" --random 0 --do level,looks,around,wrong,bare,skies,builder`:
  - **PASS** 692 modules in 36 categories, 193,879 block codes valid
  - **PASS** 76/76 buildings (5 recipes × 8 styles × 4 turns), 5/5 on gentle slope, steep slope, gully, and cliff
  - **PASS** 64/64 sky-berth tower checks (`mooring-tower 16 blocks up`, closed railing + 3-wide open berth with 9 blocks clear air)
  - **PASS** 16/16 `Bare.Check` (no bare upper wall patch > 4×3)
  - **PASS** 176 wrong examples + 8 broken-building rejections, 135/135 balconies/verandas, 114/114 procedural `Look` variants
  - **PASS** Live builder rehearsal: 44/44 buildable today (`Airship rigging yard`, `Balloon sewing hall`, `Propeller and sail shop`), 16/16 above-ground when `trunk`/`path`/`dig` are known, 2/2 scaffolding cleanup
- Visually inspected `batch04-airshipyard-sheet.png`.

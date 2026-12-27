# Batch 01 — Horizons & Hulls: Sail Loft & Shipwright's Shed

- **Branch / Base:** `gemini/modules` off `codex/kin-and-craft-rc7-handbook` (`65b961f`)
- **Theme:** First dedicated Horizons & Hulls (`sailmaker`, `shipwright`) workshops using 100% vanilla Vintage Story roles so standalone Kin & Craft passes all block checks.
- **Architecture guide:** [sail-lofts.md](../architecture/sail-lofts.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `sail-loft` | `workshop` | 7×11×4 | `any` | `gable north 7` | `1=wide south`, `2=door north`, `3=door west`, `4=door east` | Bright clerestory windows on `y1`+`y2`, wide open plank floor for cutting sails/balloon cloth, 5-long sewing bench, stacked cloth bolts (`u`), overhead tie beams (`T` on `y3`) carrying a central chandelier (`@`). |
| `shipwright-shed` | `workshop` | 7×11×3 | `ground` | `gable north 7` | `1=wide south`, `2=door north`, `3=door west`, `4=door east` | Stone floor, wide hull/cart door, seasoned timber stacks (`T`), stacked boards (`'`), central 4-long framing bench, 2 adze/tool racks (`(`) so `RoomFinder` recognizes it as `carpentersshop`. |

## Snapping Geometry Lesson

- `outside-stairs` puts port `2` (ground west) at `z=5` and port `1` (upper west, `y=4`) at `z=1` (`Δz = -4`).
- Placing `shipwright-shed` east port `4` at `z=6` and `sail-loft` east port `4` at `z=2` (`6 - 2 = 4`) lets the 7×11 `sail-loft` sit **100% flush** above the 7×11 `shipwright-shed` with zero overhang.

## Recipes Added (`recipes/workshop-trades.txt`)

- `Sail loft` (`a=sail-loft`)
- `Shipwright's shed` (`a=shipwright-shed`)
- `Sail loft and storehouse` (`a=storehouse, b=sail-loft 2 to a.2`)
- `Shipwright's yard with sail loft above` (`s=outside-stairs, a=shipwright-shed 4 to s.2, b=sail-loft 4 to s.1`)

## Verification & Visual Inspection

- `modules.exe --only "Sail loft|Shipwright" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 60/60 buildings (8 styles × 4 turns)
  - **PASS** 90/90 procedural `Look` variations
  - **PASS** 122 balconies/verandas across 40 shapes
  - **PASS** 176 wrong examples + 10 single-block damage checks refused
  - **PASS** 60/60 live builder rehearsals (4/4 recipes buildable today, 0 scaffolding left behind, max 15 footholds)
  - **Slope fit:** 4/4 on gentle slope (avg 11 dug), 4/4 on steep slope (avg 70 dug)
- **Visual polish from contact sheet:** Added flanking south gable windows (`o@1,10 o@5,10`) and centered transom (`o@2-3,10`) after inspecting the first render; re-verified clean.
- **Hazard recorded:** `modules.py` invokes `walls.main()` which modifies `kits/*.json` and removes `*-draw-gate.json` (`#635`); always restore `kits/` and `modules/walls/` after running `modules.py` when not editing walls.

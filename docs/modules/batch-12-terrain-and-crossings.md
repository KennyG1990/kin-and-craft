# Batch 12 — Bridges, Hillside Cottages & Road Outposts

- **Branch / Base:** `gemini/modules` (after Batch 11 `9709c59`)
- **Project 66 Spec:** [Batch 12 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358522392)
- **Theme:** Expand terrain-adaptive crossings, steep-slope split-level dwellings, rock-cut cliff refuges, and roadside toll outposts using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [terrain-and-crossings.md](../architecture/terrain-and-crossings.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey / Land | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `shop-bridge` | `bridge` | 9×11×6 | `ground` / `stream`, `foot=posts` | `gable north 9` | wide N & S road entries | Ponte Vecchio-style covered merchant bridge spanning a stream on timber piers, lining a central pedestrian lane with opposite market counters (`t`), display shelves, barrels (`B`), crates (`K`), and side windows looking over the water. |
| `terraced-cottage` | `hillside` | 9×9×7 | `ground` / `steep-slope` | `gable north 9` | downhill cellar door + uphill living door | Two-level bank cottage embedded into a steep slope: stone lower workshop/cellar facing downhill with interior stair climbing to an upper hearth-and-beds living storey (with a 3×3 stone pad `O` in `map3` directly under the upper firepit `F`). |
| `rock-refuge` | `mountain` | 10×10×4 | `rock` / `cliff` | rock-cut ceiling | portal S, doors N/W/E | Cliff-carved 4-bed traveler refuge behind `mountain-gate`, organized around a thick 2×2 central stone chimney (`CC`) and hearth (`F`), paired with `crossing-with-a-light-shaft` + `rock-larder` so deep halls have natural light and ventilation. |
| `customs-gatehouse` | `outpost` | 9×9×3 | `ground` / level | `gable north 9` | wide W & E cart gates, N/S doors | Stone roadside toll and customs house straddling a village approach with clerk's counter (`t`/`a`), hearth (`CF`), cargo barrels (`B`), crates (`K`), and weapon/coat racks; buildable today by the live builder. |

## Recipes Added (`recipes/{bridge,hillside,mountain,outpost}.txt`)

- `Covered merchant bridge` (`shop-bridge`, `land=stream foot=posts`)
- `Two-level hillside bank cottage` (`terraced-cottage`, `people=2 land=steep-slope`)
- `Mountain refuge hall` (`mountain-gate` + `rock-refuge` + `crossing-with-a-light-shaft` + `rock-larder`, `people=4 land=cliff`)
- `Roadside customs gatehouse` (`customs-gatehouse`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Covered merchant bridge|Two-level hillside bank cottage|Mountain refuge hall|Roadside customs gatehouse" --random 0 --do level,land,looks,around,wrong,bare,builder`:
  - **PASS** 729 modules in 36 categories, 193,879 block codes valid
  - **PASS** 16/16 level-ground buildings (`Roadside customs gatehouse` across 8 styles × 4 turns) + 1/1 on gentle slope, steep slope, gully, and cliff
  - **PASS** 48/48 uneven-ground buildings (`Covered merchant bridge` on `stream`, `Two-level hillside bank cottage` on `steep-slope`, `Mountain refuge hall` on `cliff`)
  - **PASS** 8/8 `Bare.Check` multi-storey wall check, 176 wrong examples + 2 broken-building rejections, 24/24 procedural `Look` variants
  - **PASS** Live builder rehearsal: **16/16** buildable today (`Roadside customs gatehouse`), plus **8/16** above-ground completion and **8/16** ladder-assisted completion for the terrain-embedded buildings
- Visually inspected `batch12-terrain-sheet.png` across `timber-stone`, `brick-tile`, `log-shingle`, `turf-timber`, `dressed-stone`, and `thatch-cobble` (clean pier spans over stream, crisp steep-slope split-level alignment without burial, clean cliff portal + daylight shaft, crisp stone gatehouse).

## After-Action Note

- **Routine / Lesson:** Adding a stone fireproof pad (`O` on `map3`) directly below upstairs firepits (`F@y4`) prevents `sparks would fall on boards`, and attaching `rock-larder` off `crossing-with-a-light-shaft` ensures the crossing serves at least two destinations (while regenerating `recipes.json` via `recipes.py` alongside `modules.py`).

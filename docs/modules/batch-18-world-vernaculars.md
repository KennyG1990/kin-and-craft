# Batch 18 — World Vernacular Homes: Alpine, Arid Terrace, Nordic Hall & Loggia

- **Branch / Base:** `gemini/modules` (after Batch 17 `29960eb`)
- **Project 66 Spec:** [Batch 18 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358533531)
- **Theme:** Maximize regional and cultural architectural silhouette diversity across Vintage Story's eight building styles (`turf-timber`, `mudbrick-flat`, `brick-tile`, `log-shingle`, `timber-stone`, `dressed-stone`, `thatch-cobble`, `wattle-reed`) using 100% vanilla block roles (`shared.json`).
- **Architecture guide:** [world-vernaculars.md](../architecture/world-vernaculars.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `alpine-chalet` | `living` | 9×11×7 | `ground` | `gable north 9` | N, W, E doors + open S porch/balcony | Tyrolean stone-base dairy/woodstore (`%` walls) supporting a warm timber-framed upper 3-bed chalet (`#` walls) with a stone-padded hearth (`O` on `map3`) and recessed covered front balcony (`IfffffffI`) tucked beneath the broad gable eaves. |
| `adobe-terrace-house` | `living` | 9×9×8 | `ground` | stepped flat masonry roof (`sides yard`) | N, S, W, E doors | Pueblo / Mediterranean stepped two-tier terrace home (`floor O@1-7,1-7`): cool walled ground hearth hall climbing up to a sunlit open-air rooftop garden terrace (`≡` parapet, corner lanterns `,`, bench `a`, planter `j`) in front of a flat-roofed upper 2-bed sleeping pavilion (`map7`). |
| `timber-longhouse` | `living` | 9×15×4 | `ground` | `gable north 9` | N, S, W, E doors | Grand Norse / Slavic 6-bed extended-family hall-house (`underfoot earth`) centered on a glowing open firepit (`F`), framed by four hall pillars (`I`), overhead tie beams (`T@y3`), and twin hanging chandeliers (`@`). |
| `loggia-house` | `living` | 9×9×4 | `ground` | `hip 9` | N, W, E doors + open S loggia | Hip-roofed Mediterranean stone-and-plaster villa home (`sides open`, `inner walls`) fronted by a full-width three-arch shaded stone loggia (`%..%.%..%` with continuous stone lintel at `y3`) opening into a 2-bed hearth parlour. |

## Recipes Added (`recipes/home.txt`)

- `Alpine timber chalet` (`alpine-chalet`, `people=3`)
- `Alpine chalet with dairy larder` (`alpine-chalet` + `game-larder`, `people=3`)
- `Stepped rooftop terrace house` (`adobe-terrace-house`, `people=2`)
- `Great timber longhouse` (`timber-longhouse`, `people=6`)
- `Mediterranean loggia house` (`loggia-house`, `people=2`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Alpine timber chalet|Alpine chalet with dairy larder|Stepped rooftop terrace house|Great timber longhouse|Mediterranean loggia house" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 753 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 level buildings (5 recipes × 8 styles × 4 turns), 5/5 on gentle slope, steep slope, gully, and cliff
  - **NOTE** 0/1 bedroom walk-throughs
  - **PASS** 120/120 procedural `Look` variants, 168/168 balconies/verandas, 176 wrong + 10 broken-building rejections, 0 bare walls
  - **PASS** Live builder rehearsal: **14/16** today + **32/32** above-ground completion (0 ladders needed on all four dig/terrace homes)
- Visually inspected `batch18-world-vernacular-sheet.png` across `log-shingle`, `timber-stone`, `mudbrick-flat`, `brick-tile`, `turf-timber`, and `dressed-stone` (distinct Alpine balcony chalet, iconic Pueblo/Mediterranean stepped rooftop terrace, sweeping Norse longhouse, clean 3-arch stone loggia).

## After-Action Note

- **Routine:** When crafting stepped multi-level `sides yard` buildings (`adobe-terrace-house`), write explicit `map5` and `map6` layers for partial upper pavilions (since `sides yard` does not auto-extrude interior wall rings like `inner walls` does) and explicitly mark upper door halves (`"`).

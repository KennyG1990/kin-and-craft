# Batch 19 — Riverfront, Marsh & Canal Architecture (Watershed)

- **Branch / Base:** `gemini/modules` (after Batch 18 `aca53ba`)
- **Project 66 Spec:** [Batch 19 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358894293)
- **Theme:** Expand **Watershed** and **Horizons & Hulls** water-adapted settlements across `stream`, `marsh`, `gully`, and `bay` terrain fixtures using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [watershed-settlements.md](../architecture/watershed-settlements.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey / Land | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `toll-bridge` | `bridge` | 9×13×6 | `ground` / `stream`, `foot=posts` | `gable north 9` | N & S road entries | Fortified stone-piered covered crossing (`spans`, `level 1`) with stone parapets (`≡`) along approaches, central masonry toll booth (`ta`, `c`/`d`, `B`, `K`), side windows (`o`), and twin chandeliers (`@`) under `y5` tie beams. |
| `marsh-stilt-house` | `bridge` | 7×9×5 | `ground` / `marsh`, `foot=posts` | `hip 7` | `1=path north floor` | Two-bed wetland reed-gatherer's cottage (`spans`, `level 2`) raised on timber pilings above bog water, with front fenced deck, 3×3 stone fireproof pad (`O` on `map1`) under corner hearth (`CF`), reed bale (`y`), crocks (`v`), and warm beds (`b`/`"`). |
| `water-forge` | `gully` | 7×13×5 | `ground` / `gully`, `foot=posts` | `gable north 7` | N & S doors | Water-powered brookside tilt-hammer smithy (`trades smith`, `underfoot stone`, `edge stone`) combining a full north-bank forge (`CF`, anvil `A`, grindstone `G`, bellows `m`) with a closed overhead bevel-gear drive train (`Q -> │ -> ╬ -> ═ -> Φ -> │ -> Q`) straddling the brook; buildable today. |
| `canal-house` | `gully` | 7×11×7 | `ground` / `bay`, `foot=posts` | `gable north 7` | N, W, E doors + S water landing | Two-storey Dutch/Venetian canal merchant dwelling (`sides open`, `inner walls`) straddling the harbor bank: dry north street warehouse and covered over-water loading landing below, with a bright 2-bed apartment and stone-padded hearth (`O` on `map3`) above. |

## Recipes Added (`recipes/bridge.txt`, `recipes/gully.txt`)

- `Fortified toll bridge` (`toll-bridge`, `land=stream foot=posts`)
- `Marshland stilt house` (`marsh-stilt-house`, `people=2 land=marsh foot=posts`)
- `Water-powered brook smithy` (`water-forge`, `trade=smith land=gully foot=posts`)
- `Waterside canal merchant house` (`canal-house`, `people=2 land=bay foot=posts`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Fortified toll bridge|Marshland stilt house|Water-powered brook smithy|Waterside canal merchant house" --random 0 --do level,land,looks,around,wrong,bare,builder`:
  - **PASS** 757 modules in 36 categories, 193,879 block codes valid
  - **PASS** 64/64 uneven-ground buildings across all 4 terrain fixtures (`stream`, `marsh`, `gully`, `bay` × 8 styles × 2 turns)
  - **PASS** 0 bare walls, 176 wrong examples rejected, 167 balconies/verandas clean
  - **PASS** Live builder rehearsal: **21/21** buildable today (`Water-powered brook smithy`), plus **8/8** above-ground completion for `canal-house` (0 ladders needed)
- Visually inspected `batch19-watershed-sheet.png` across `dressed-stone`, `timber-stone`, `wattle-reed`, `thatch-cobble`, and `brick-tile` (clean stone bridge piers over stream, crisp pilings over marsh water, visible bevel-gear shaft inside brook smithy, iconic two-storey canal merchant house over deep bay water).

## After-Action Note

- **Routine:** Stilted `spans` + `level 2` cabins (`marsh-stilt-house`) should define explicit `map2`/`map3`/`map4` walls (with `"` above interior doors `{`) and embed a 3×3 stone pad (`O`) into `map1` directly below any elevated hearth `F`.

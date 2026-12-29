# Batch 15 — Harbor, Lighthouse & Coastal Fishing Village

- **Branch / Base:** `gemini/modules` (after Batch 14 `5dce516`)
- **Project 66 Spec:** [Batch 15 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358533446)
- **Theme:** Expand coastal and harbor districts for **Horizons & Hulls** and **Watershed** with headland lighthouses, deep-bay shipwright drydocks, net-mending lofts, and fisher cottages using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [harbor-and-coast.md](../architecture/harbor-and-coast.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey / Land | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `harbor-lighthouse` | `tower` | 9×9×20 | `ground` / `high-shore` | `cap hip 1-7,1-7 15` | `1=path north path` | Coastal headland stone lighthouse (`sides yard`) perched dry above the sea with a south cliff-edge stone seawall (`%≡≡≡≡≡≡≡%`) and two corner cliff lanterns (`,`), spiral climb around a masonry core, fireproof stone beacon deck (`O` on `map11`), and open pillared brazier gallery (`F@4,12,4`). |
| `drydock-slip` | `gully` | 9×11×4 | `ground` / `bay`, `foot=posts` | `gable north 9` | wide N cart gate, W & E doors | Waterfront shipwright repair slipway (`sides open`, `inner walls`): dry north tackle/caulking room on the bank opening via `{` onto a wide, roofed over-water timber work deck (`floor =@0-8,5-10`) lined with keel cradle beams (`T`), tar barrels (`B`), and rope crates (`K`). |
| `net-loft` | `workshop` | 7×9×3 | `ground` / level | `gable north 7` | N, S, W, E doors | Coastal net-mending & cordage workshop (`trades weaver`) with stacked canvas/netting bolts (`u`), tar barrels (`B`), crates (`K`), wide mending tables (`tt`), tool racks (`(`/`)`), and bright windows; buildable today. |
| `fishermans-cottage` | `living` | 7×9×3 | `ground` / level | `gable north 7` | N, S, W, E doors | Snug two-bed coastal home with corner hearth (`CF`), dining tables (`ta`), salted-fish barrels (`B`), pickled crocks (`v`), and drying shelves (`E`/`W`); buildable today. |

## Recipes Added (`recipes/{gully,workshop-trades,home}.txt`)

- `Harbor lighthouse` (`harbor-lighthouse`, `land=high-shore`)
- `Harbor drydock and slipway` (`drydock-slip`, `trade=carpenter land=bay foot=posts`)
- `Net and cordage loft` (`net-loft`, `trade=weaver`)
- `Harbor net loft and store` (`net-loft` + `small-store`, `trade=weaver`)
- `Fisherman's cottage` (`fishermans-cottage`, `people=2`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Harbor lighthouse|Harbor drydock and slipway|Net and cordage loft|Harbor net loft and store|Fisherman's cottage" --random 0 --do level,land,looks,around,wrong,bare,builder`:
  - **PASS** 741 modules in 36 categories, 193,879 block codes valid
  - **PASS** 48/48 level buildings (3 recipes × 8 styles × 4 turns), 3/3 on gentle slope, steep slope, gully, and cliff
  - **PASS** 30/30 uneven-ground buildings (`Harbor lighthouse` on `high-shore`, `Harbor drydock and slipway` on `bay`)
  - **PASS** 72/72 procedural `Look` variants, 164/164 balconies/verandas, 176 wrong + 11 broken-building rejections
  - **PASS** Live builder rehearsal: **50/50** buildable today (`Fisherman's cottage`, `Net and cordage loft`, `Harbor net loft and store`) + **15/15** above-ground completion (0 ladders needed even on the 20-tall lighthouse!)
- Visually inspected `batch15-harbor-sheet.png` across `dressed-stone`, `timber-stone`, `log-shingle`, `brick-tile`, and `turf-timber` (dramatic headland lighthouse with cliff seawall & glowing beacon fire, clean over-water piling slipway, crisp coastal cottage & net loft).

## After-Action Note

- **Lesson:** Never declare `sign ═ ridge east` in a notes file that uses `═` for mechanical axles (`notes/gully.txt` / `watermill-house`) — the Milestone 15 full-library `--do used` sweep caught that override immediately, and housing `harbor-lighthouse` in `notes/tower.txt` (where roof signs already live cleanly) restored `watermill-house` and passed **65/65** new modules and **680/680** uneven-ground buildings. On `land=high-shore`, requiring `.bbbbbbbbb.` across the south tower row and `.....w.....` on the outer south apron places the tower firmly on dry headland directly above the drop, and lining the south drop edge with a low stone seawall (`%≡≡≡≡≡≡≡%`) satisfies the 4-block drop guard while framing the cliff visually.

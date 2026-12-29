# Batch 17 — Defensive Gatehouses, Watchtowers & Bastions

- **Branch / Base:** `gemini/modules` (after Batch 16 `2295be3`)
- **Project 66 Spec:** [Batch 17 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358533508)
- **Theme:** Expand **Edge & Sinew** fortified settlements with twin-chambered barbican gatehouses, crenellated curtain-wall bastions, stone garrison barracks, and compact frontier signal beacons using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [fortifications.md](../architecture/fortifications.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `barbican-gate` | `defence` | 11×5×7 | `ground` | `gable east 5` | `1=walk west; 2=walk east` | Twin-chamber stone cart gatehouse (`underfoot stone`, `sides open`, `edge stone`) with central 2-wide cart tunnel, flanking west/east guard rooms via `D` doors, continuous `map3` floor edge matching `rampart`/`rampart-stairs`, and roofed upper fighting gallery. |
| `bastion-tower` | `defence` | 9×9×10 | `ground` | crenellated battlements (`sides yard`) | `1=door south; 2=walk west; 3=walk east` | Heavy crenellated curtain-wall bastion tower with ground armory (`†`, `B`, `K`, `c`/`d`), mid-level `walk west/east` wall-walk guard chamber with continuous `map3` edge (`z=1..3`), wall-mounted interior stairs, and full `O` stone battlement deck with watch brazier (`F`). |
| `garrison-barracks` | `defence` | 9×12×4 | `ground` | `gable north 9` | N, S, W, E doors | Fortified stone guard barracks (`underfoot stone`, `edge stone`) sleeping 6 guards between armour stand (`†`), weapon racks (`(`/`)`), mess tables (`ta`), hearth (`CF`), and overhead tie beams (`T@y3`); buildable today. |
| `signal-beacon` | `defence` | 7×7×10 | `ground` | crenellated battlements (`sides yard`) | `1=door south` | Compact stone frontier watchtower with ground armory (`†`, `(`, `c`/`d`), watchman's mid-level bunk (`b`/`"`), and open fireproof stone battlement crown (`O` pad on `map7`) with blazing signal fire (`F`). |

## Recipes Added (`recipes/defence.txt`)

- `Barbican gatehouse with rampart stairs` (`barbican-gate` + `rampart-stairs`)
- `Curtain wall with barbican and bastion` (`barbican-gate` + `rampart` + `bastion-tower` + `rampart-stairs`)
- `Stone bastion tower` (`bastion-tower`)
- `Garrison guard barracks` (`garrison-barracks`, `people=6`)
- `Frontier signal beacon` (`signal-beacon`, `people=1`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Barbican gatehouse with rampart stairs|Curtain wall with barbican and bastion|Stone bastion tower|Garrison guard barracks|Frontier signal beacon" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 749 modules in 36 categories, 193,879 block codes valid
  - **PASS** 76/76 level buildings (5 recipes × 8 styles × 4 turns), 5/5 on gentle slope, steep slope, gully, and cliff
  - **PASS** 114/114 procedural `Look` variants, 166/166 balconies/verandas, 176 wrong + 9 broken-building rejections, 0 bare walls
  - **PASS** Live builder rehearsal: **16/16** buildable today (`Garrison guard barracks`), plus **30/30** above-ground completion across all 4 stone fortifications (0 ladders needed!)
- Visually inspected `batch17-defence-sheet.png` across `dressed-stone`, `timber-stone`, and `thatch-cobble` (seamless continuous wall-walk through `rampart-stairs` -> `bastion-tower` -> `rampart` -> `barbican-gate`, crisp crenellations and glowing rooftop braziers).

## After-Action Note

- **Lesson:** Any fortification module joining `defence/rampart` or `defence/rampart-stairs` at `walk west/east` (`y=4, z=1..2`) must put `=` (`floor`) all the way to the east/west edges on `map3` (`z=1..3`) so the shared boundary agrees with `rampart`'s `y3 =@0-6,1-3`. Also, `sides yard` towers use explicit `floor O@...` rather than `underfoot stone`, and interior stairs must hug a wall so steps never float.

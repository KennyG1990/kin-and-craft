# Batch 24 — Subterranean Ice Houses, Vaults, Crypts & Cisterns

- **Branch / Base:** `gemini/modules` (after Batch 23 `6fc728d`)
- **Project 66 Spec:** [Batch 24 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358916806)
- **Theme:** Deepen underground settlement architecture for **Fracture & Foundry** and **Watershed** with four `high 3` stone-walled subterranean chambers (`cellar`, `basement`, `tunnel`) validated across all 10 regional styles.
- **Architecture guide:** [subterranean-vaults.md](../architecture/subterranean-vaults.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Ports | Key Design Notes |
|---|---|---:|---|---|---|
| `ice-house` | `cellar` | 9×9×3 | `under` (`room cellar`) | S door; N, W, E shut doors | Deep stone cold chamber (`edge stone`, `underfoot stone`) built around a recessed 3×3 icy water basin (`floor w@3-5,3-5`), insulated by corner straw bales (`y`), sealed crocks (`v`), barrels (`B`), wall shelves (`E`/`W`), and 8 wall sconces. |
| `smugglers-vault` | `cellar` | 9×7×3 | `under` (`room cellar`) | W, E, S shut doors | Secret subterranean barrel-and-treasury vault behind shut doors (`edge stone`, `underfoot stone`) with twin masonry piers (`%@3,2`, `%@5,2`), double-stacked vintage barrels (`B`), locked chests (`e`/`c`/`d`), trade crates (`K`), and counting desk (`ta`). |
| `stone-ossuary` | `basement` | 11×9×3 | `under` | `1=stairs up north must`; E, W, S shut doors | Solemn pillared underground crypt (`edge stone`, `underfoot stone`, `above 1@1,1-4`) descending directly from `cellar-way`: four stone piers framing a lantern-lit stone memorial altar (`t` + `,`), quiet benches (`a`), urns (`v`/`j`), and reliquary chests (`e`/`d`). |
| `cistern-gallery` | `tunnel` | 9×11×3 | `under` | N, S doors; W, E shut doors | Byzantine/Roman subterranean water reservoir (`edge stone`, `underfoot stone`) with a recessed 3×7 stone-curbed water channel (`floor w@3-5,2-8`), four vaulted masonry piers, twin dry walkways, water jars, and 8 sconces. |

## Recipes Added (`recipes/levels.txt`, `recipes/basement.txt`, `recipes/tunnel.txt`)

- `Sunken stone ice house` (`cellar-steps` + `ice-house`)
- `Hidden treasury cellar` (`cellar-way` + `cold-cellar` + `smugglers-vault` + `hearth-room`)
- `House over a stone crypt` (`cellar-way` + `stone-ossuary` + `hearth-room`)
- `Vaulted underground cistern` (`cellar-way` + `cold-cellar` + `vaulted-tunnel` + `cistern-gallery` + `hearth-room`)
- `Subterranean cistern and smuggler vault` (`cellar-steps` + `ice-house` + `cistern-gallery` + `smugglers-vault`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Sunken stone ice house|Hidden treasury cellar|House over a stone crypt|Vaulted underground cistern|Subterranean cistern and smuggler vault" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 777 modules in 36 categories and 10 styles, 233,686 block codes valid
  - **PASS** 100/100 level buildings (5 recipes × 10 styles × 4 turns), 150/150 look variations, 0 bare walls
  - **PASS** All underground cells lit (`>= 8` light level), all piers, stairs, and chests accessible
- Visually inspected `batch24-subterranean-sheet.png` across `dressed-stone`, `plaster-terracotta`, `copper-ashlar`, `timber-stone`, and `brick-tile`.

## After-Action Note

- **Routine:** Placing south-facing chests `e` (`chest south`) directly behind masonry vault piers blocks their front opening; flanking the piers with `Be...eB` and keeping the central cross-corridor `z=3` unobstructed gives 100% access to every chest, barrel, and vault alcove.

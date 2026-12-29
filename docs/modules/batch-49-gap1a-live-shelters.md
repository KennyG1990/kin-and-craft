# Batch 49 — Gap 1A: Live Camp Stores, Grain Fields & Gardens (`Shelters.cs`)

- **Project 66 Spec:** `[SPEC] 20x70 Gap 1` (`PVTI_lAHODy9vBc4BvnC4zhVtV78`)
- **Project 66 Draft:** `[MODULES] Batch 49 — Gap 1A: Live Camp Stores, Grain Fields & Gardens (Shelters.cs)` (`PVTI_lAHODy9vBc4BvnC4zhVtXLw`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md)

## Added Live Modules (`+4`, library total: `865`)

| Module | Category | Live `Shelters.cs` Multiplier & Medieval Silhouette |
|---|---|---|
| `storage/gabled-camp-store` | `storage` | Live camp stores **`1 -> 3`**: `5×4`, all 9 `"land": true` survival styles, 3-walled medieval north-gabled alcoved storehouse open south (`chest: 4`, `<= 60` logs) |
| `storage/hip-camp-store` | `storage` | Live camp stores **`1 -> 3`**: `5×5`, all 9 `"land": true` survival styles, square hip-roofed L-wall medieval corner storehouse (`chest: 4`, `<= 60` logs) |
| `field/crossed-grain-field` | `field` | Live grain fields **`3 -> 4`**: `11×9`, `all` styles, 24 `tilth` beds in 4 medieval furrow quadrants separated by a central grass cross-path |
| `field/walled-patch-garden` | `field` | Live vegetable gardens **`5 -> 6`**: `9×7`, `all` styles, 10 `tilth` beds in a horseshoe cottage vegetable patch |

## Added Recipes (`+2`, library total: `686`)

1. **Four-quarter grain field** — `crossed-grain-field`
2. **Horseshoe patch garden** — `walled-patch-garden`
*(The 2 `"land": true` camp stores are automatically exercised by `--shelters` and `--making` across all 9 survival styles.)*

## Validation Evidence

- `.\tests\modules\bin\Release\net10.0\modules.exe --threads 6 --shelters`:
  - **PASS** `108` camp stores (`36 -> 108` = **3× live store variety**, at `3,888` places), `1,440` gardens (`1,152 -> 1,440`, at `12,960` places), `180` pens, `36` each kiln/bakehouse/smithy/glassworks/charcoal.
- `.\tests\modules\bin\Release\net10.0\modules.exe --threads 6 --making`:
  - **PASS** across all `9` `"land": true` survival styles (`9 × 840 = 7,560` cases, `0` log-cap violations including flush-eave `log-wood`, balanced `89–124 / 1,000`).
- `.\tests\modules\bin\Release\net10.0\modules.exe --one --threads 6 --do level,land,used`:
  - **PASS** `571/571` level + `115/115` uneven (`686` recipes), **`865/865` modules covered (`0` unused modules)**.
- Visual inspection of `batch49-gap1a-shelters-sheet.png` verified clean 4-quarter cross-pathed grain field & horseshoe patch garden geometry.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).

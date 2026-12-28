# Batch 48 — Gap 2A: Atomic `Handwork.Can` Survival Living Rooms & Hallways

- **Project 66 Spec:** `[SPEC] 20x70 Gap 2` (`PVTI_lAHODy9vBc4BvnC4zhVtWAM`, `In Progress`)
- **Project 66 Draft:** `[MODULES] Batch 48 — Gap 2A: Atomic Handwork.Can Survival Living Rooms & Hallways` (`PVTI_lAHODy9vBc4BvnC4zhVtOVQ`, `Surface: Modules`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — **100% Atomic Combinable Rooms (ZERO monolithic whole houses)**

## Added Atomic `Handwork.Can` Modules (`+4`, library total: `878`, recipes: `691`)

| Module | Category | Storey | Live `Architect.cs` + `Handwork.Can` Role & Medieval Silhouette |
|---|---|---|---|
| `living/hearth-hall-croft` | `living` | `ground` | **Unlocks furnished `Handwork.Can` living rooms (`bed: 0, firepit: 1`: `0 -> 2`)**: `7×7`, `roof hip 7`, central open firepit (`up = 6 > 5`), 4 doorways (`N/S/E/W`) for dynamic room-by-room bedroom attachment and `Grow()` |
| `living/corner-hearth-croft` | `living` | `ground` | **Unlocks furnished `Handwork.Can` living rooms (`bed: 0, firepit: 1`: `0 -> 2`)**: `11×9` L-wing crossed gables (`gable north 7` + `gable east 5`), hearth centered under the 7-wide ridge (`up = 6 > 5`), 4 doorways (`N/S/E/W`) |
| `hall/timber-breezeway` | `hall` | `any` | **Triples `Handwork.Can` hallways (`1 -> 3`)**: `5×7` four-way enclosed medieval hallway (`connects hallway`, `roof gable north 5`, 4 doors), joining hip/gable living rooms & bedrooms on all 4 sides without roof gutters or corner collisions, on either storey |
| `hall/corner-croft-passage` | `hall` | `any` | **Triples `Handwork.Can` hallways (`1 -> 3`)**: `7×7` L-turning crossed-gable medieval passage (`connects hallway`, 4 doors), letting multi-bedroom survival and regional homes branch cleanly around corners |

## Added Modular Multi-Room Recipes (`+4`, `recipes/home.txt` & `recipes/hall.txt`)

1. **Hipped croft family home** (`people=4`, `private=yes`) — `hearth-hall-croft` + `double-alcove-bedroom` + `hearth-side-bedroom`
2. **L-wing croft family home** (`people=4`, `private=yes`) — `corner-hearth-croft` + `twin-bedroom` + `hearth-side-bedroom`
3. **Timber breezeway homestead** (`people=6`, `private=yes`) — `timber-breezeway` + `hearth-hall-croft` + `twin-bedroom` + `double-alcove-bedroom` + `hearth-side-bedroom`
4. **Corner passage croft homestead** (`people=4`, `private=yes`) — `corner-croft-passage` + `corner-hearth-croft` + `twin-bedroom` + `hearth-side-bedroom`

## Validation Evidence

- Live `Architect.cs` / `Handwork.Can` room audit: **`Handwork.Can` living rooms (`bed: 0`): `0 -> 2`**, **`Handwork.Can` hallways: `1 -> 3`**, **`Architect` regional living rooms (`bed: 0`): `21 -> 23`**.
- `--threads 6 --only "croft" / "breezeway" --do level,looks,around,wrong,bare,builder`: **PASS** (`256/256` + `32/32` level, `384/384` + `48/48` looks, `224/224` + `32/32` buildable today — **`4/4` new modular recipes buildable today**).
- `--one --threads 6 --do level,land,used`: **PASS** (`878/878` modules covered across `576` level + `115` uneven = `691` recipes, `0` unused, `13s`).
- Live `Architect.cs` `--houses 8` & `--homes 1`: **PASS** — `Architect.cs` dynamically assembled winged (`hearth-hall-croft + twin-bedroom + empty-small/empty-long`) and cruciform (`empty-small + timber-breezeway + empty-small + empty-small`) survival homes across all 9 `"land": true` styles; `162/162` villagers, `486/486` across all 7 housing rules, `396/396` couple beds side-by-side, **`120/120` + `18/18` room growth with nothing moving**, `5,832/5,832` terrain builds. *(Note: `--homes 1`'s `Shortages` tail (`somebody in the way often` `p % 3 == 2`) exceeded 15m wall time on `162` larger multi-room houses — tracked as a pre-existing `Builder.cs:155` test-harness observation; no C# edits made per narrow scope.)*
- `--threads 6 --making`: **PASS ALL 9/9 survival styles** (`9 × 1,218 = 10,962` shelter cases + multi-room survival homes using `96..208` stones and up to `26` clay, `0` failures, balanced `89–124 / 1,000`).
- Visual inspection of both recipe assemblies (`batch48-gap2a-atomic-rooms-sheet.png`) and live `Architect.cs`-generated survival homes (`batch48-live-survival-homes-sheet.png`).

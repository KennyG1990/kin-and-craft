# Batch 22 — New Architectural House Styles & Survival Cottages

- **Branch / Base:** `gemini/modules` (after Batch 21 `e569820`)
- **Project 66 Spec:** [Batch 22 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358916673)
- **Theme:** Multiply visual variety across EVERY village by adding four distinct vanilla-block architectural house styles (two `"land": true` survival styles + two regional village styles) alongside four 100% `Handwork.Can` live-builder residential modules designed for `Architect.cs` home assembly and room growth.
- **Architecture guide:** [regional-house-styles.md](../architecture/regional-house-styles.md)

## Architectural Styles Added (`Villagers/assets/kinandcraft/config/villagermodules/styles/`)

| Style | Kind | Palette & Roofs | Front Variations |
|---|---|---|---|
| `laid-logs-thatch` | Survival (`land: true`) | Horizontal stacked logs (`log-placed-{wood}-{axis}`), cobblestone base, vertical corner logs, golden `thatch` roof | `logs up to the ridge`, `boarded gables` |
| `log-sod` | Survival (`land: true`) | Timber boards (`planks-{wood}-ud`), cobblestone base, vertical corner logs, living green `sod` roof | `plain boards`, `posts in the walls` (`frame: [3, 4]`) |
| `plaster-terracotta` | Regional village | Whitewashed `plaster-plain`, `plaster-square`, warm `daub` (`tan`/`yellow`/`orange`/`pink`/`ash`), pale `limestone`/`sandstone` stonebrick bases, `redclay`/`orangeclay`/`tanclay`/`fireclay` hipped tile roofs | `whitewashed`, `framed plaster`, `ochre stucco`, `limestone below` |
| `copper-ashlar` | Regional village | Dark `basalt`/`granite`/`slate`/`andesite`/`phyllite` ashlar and dressed quoins, `walnut`/`larch`/`oak`/`maple` sleek doors, patinated `copper` (plus `slate`/`blackclay`) roofs | `ashlar and copper`, `banded stone`, `timber crown`, `pilasters` |

## Modules Added (100% `Handwork.Can` Live-Builder Ready)

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `empty-u-nook` | `empty` | 9×9×3 | `ground` | Crossed `gable north 5` + `gable east 5` | N, S, E, W doors | Cruciform 4-alcove bare room (`empty 33`, 10 trades); zero furniture, 4-way growth ready, **buildable today**. |
| `peat-crofters-hut` | `living` | 7×7×3 | `ground` | `gable north 7` | N, S, E, W doors | Compact 1-bed survival croft with central ridge-vented open firepit (`up=6`), pure `Handwork.Can` roles, 4 growth doors; **buildable today**. |
| `twin-gable-cottage` | `living` | 9×9×4 | `ground` | Crossed `gable north 5` + `gable east 5` | N, S, E, W doors | Lofty `high 4` two-bed survival family cottage with central firepit directly beneath the crossed ridge peak (`up=6`), twin north beds, sunlit east bay; **buildable today**. |
| `double-alcove-bedroom` | `bedroom` | 5×7×3 | `any` | `gable north 5` | S, W, E doors | Compact 5-wide two-bed sleeping chamber with side-by-side double bed (`bb`/`""`), bedside nook, usable on ground or upper storeys in all 6 survival styles and all 10 regional styles without disturbing a 7×7 hip roof during growth; **buildable today**. |

## Recipes Added (`recipes/empty.txt`, `recipes/home.txt`)

- `Empty cross-nook room` (`empty-u-nook`)
- `Compact hearth croft` (`peat-crofters-hut`, `people=1`)
- `Cross-wing hearth cottage` (`twin-gable-cottage`, `people=2`)
- `Croft with sleeping alcove wing` (`peat-crofters-hut` + `double-alcove-bedroom`, `people=3 private=yes`)
- `Cross-wing family cottage` (`twin-gable-cottage` + `double-alcove-bedroom`, `people=4 private=yes`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --shelters` & `--making`: **PASS** across all **6 `"land": true` survival styles** (`cob-sod`, `cob-thatch`, `laid-logs-thatch`, `laid-logs`, `log-sod`, `log-thatch`), evenly distributed across 1,000 villages, with all 5 hand-maintained camp shelters (`store-shelter`, `bakehouse-shelter`, `glassworks-shelter`, `kiln-shelter`, `smithy-shelter`) extended to support `laid-logs-thatch` and `log-sod` (**756/756** cases per style).
- `modules.exe --threads 6 --do rooms`: **PASS** all **12 empty rooms** across **107 trades**.
- `modules.exe --threads 6 --homes 1`: **PASS** 279/279 side-by-side couple beds, 342/342 across all 7 housing rules, 84/84 room growth, 24/24 village yards, and **0 failures** on all 4 new Batch 22 styles (`laid-logs-thatch`, `log-sod` with `half-hip`, `plaster-terracotta`, `copper-ashlar`) and all 4 new Batch 22 modules. *(Observed pre-existing baseline note: RC7 `cob-sod` and `cob-thatch` both list `"hip"` in `"ends"`, and growing a wing onto a `7×7` hip pyramid replaces 46 roof/wall parts vs `Homes.cs:199`'s 40-part threshold; left untouched to keep Batch 22 narrow.)*
- `modules.exe --threads 6 --only "..." --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 769 modules in 36 categories and **10** regular styles, **233,686** style block codes verified against 13,875 game blocks
  - **PASS** 100/100 level buildings (5 recipes × 10 styles × 4 turns), 150/150 look variations across 44 fronts, 0/2 bedroom walk-throughs, 181/181 balconies/verandas
  - **PASS** **5/5 recipes buildable today** (100/100 live builder rehearsal, 0 ladders needed)
- Visually inspected both `batch22-styles-cottages-sheet.png` (new `plaster-terracotta` and `copper-ashlar` styles) and `batch22-land-styles-sheet.png` (new `laid-logs-thatch` and `log-sod` survival houses from `--houses 3`).

## After-Action Note

- **Lesson:** Two critical discoveries when adding `"land": true` survival styles and `Handwork.Can` residential modules:
  1. The 5 hand-maintained camp shelter JSONs (`modules/{storage,workshop}/*-shelter.json`) explicitly enumerate `"styles"` rather than `"all"`; always register every new `"land": true` style in those 5 files and verify with `--shelters` + `--making` (756 cases each) + `--homes`.
  2. For chimney-free `Handwork.Can` rooms (`Check.cs:390`), smoke vents cleanly when `up > 5` beneath the roof peak (`gable 7` at `high 3` or `gable 5` at `high 4`), beds in 2-person rooms must sit side-by-side (`bb`/`""`) for `Homes.Try`'s couple rule, and omitting explicit `floor` lines keeps `m.Below.Length == 0` for `Architect.cs`.

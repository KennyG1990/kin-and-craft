# Batch 51 — Gap 1C: Live Kiln, Glassworks & Charcoal Shelters (Completes Priority 1 / Gap 1)

- **Project 66 Spec:** `[SPEC] 20x70 Gap 1` (`PVTI_lAHODy9vBc4BvnC4zhVtV78` -> `Review` / `Awaiting: Ken`)
- **Project 66 Draft:** `[MODULES] Batch 51 — Gap 1C: Live Kiln, Glassworks & Charcoal Shelters (Shelters.cs)` (`PVTI_lAHODy9vBc4BvnC4zhVtczE`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md)

## Added Live Shelters (`+5`, library total: `874`, recipes: `687`)

| Module | Category | Live `Shelters.cs` Multiplier & Medieval Silhouette |
|---|---|---|
| `workshop/hip-kiln-shelter` | `workshop` | Live kilns **`1 -> 3`**: `5×6`, `sides open`, `roof hip 5`, 4 corner timber posts (`I###I`) + north wind-wall + twin clay chests + central ground-sunk firing pit (`X@(2,3)`), all 9 `"land": true` styles |
| `workshop/lean-to-kiln-shelter` | `workshop` | Live kilns **`1 -> 3`**: `7×5`, `sides open`, `roof lean-to north 5`, broad sloped lean-to kiln shed (`#######`) behind twin clay chests and central ground-sunk firing pit (`X@(3,3)`), all 9 `"land": true` styles (`<= 60` logs) |
| `workshop/hip-glassworks-shelter` | `workshop` | Live glassworks **`1 -> 3`**: `5×6`, `trades glass`, `sides open`, `roof hip 5`, 4 corner timber posts (`I###I`) sheltering twin quartz/glass chests behind freestanding bloomery furnace (`!`) and flue (`U`), all 9 `"land": true` styles (`<= 60` logs) |
| `workshop/lean-to-glassworks-shelter` | `workshop` | Live glassworks **`1 -> 3`**: `7×5`, `trades glass`, `sides open`, `roof lean-to north 5`, broad sloped medieval glassworks shed (`#######`) with flanking chests and central bloomery (`!`) + flue (`U`), all 9 `"land": true` styles (`<= 60` logs) |
| `workshop/fenced-charcoal-yard` | `workshop` | Live charcoal yards **`1 -> 2`**: `11×9`, `sides yard`, `styles all`, rough-hewn timber fence + east gate (`Λ`) keeping 3–4 blocks of clear turf around the central 2×2 charcoal pit (`XX`/`XX`) (+ recipe `Fenced charcoal yard` in `recipes/field.txt`) |

## Gap 1 Completion Scorecard (Batches 49 + 50 + 51)

| Live `Shelters.cs` Facility | Baseline Options | After Gap 1 (`874` modules) | `--shelters` Verified Count |
|---|---:|---:|---|
| Camp stores (`store`) | 1 | **3** | `36 -> 108` (`3,888` places) |
| Smithies (`smithy`) | 1 | **3** | `36 -> 108` (`3,888` places) |
| Bakehouses (`bakehouse`) | 1 | **3** | `36 -> 108` (`3,888` places) |
| Pottery kilns (`kiln`) | 1 | **3** | `36 -> 108` (`3,888` places) |
| Glassworks (`glassworks`) | 1 | **3** | `36 -> 108` (`3,888` places) |
| Charcoal pits (`charcoal`) | 1 | **2** | `36 -> 72` (`2,592` places) |
| Grain fields (`field`) | 3 | **4** | `3 -> 4` live `16..31` tilth fields |
| Vegetable gardens (`garden`) | 5 | **6** | `1,152 -> 1,440` (`12,960` places) |
| Animal pens (`pen`) | 5 | **5** | `180` (`6,480` places) |

## Validation Evidence

- `--shelters`: **PASS** (`874` modules, `351,323` block codes, **`108` kilns**, **`108` bakehouses**, **`108` smithies**, **`108` glassworks**, **`72` charcoal pits**, **`108` camp stores**, **`180` pens**, **`1,440` gardens**).
- `--making`: **PASS ALL 9/9 survival styles** (`9 × 1,218 = 10,962` shelter cases, `0` failures, `0` log-cap violations, balanced `89–124 / 1,000`).
- `--one --threads 6 --do level,land,used`: **PASS** (`572/572` level + `115/115` uneven = `687` recipes, **`874/874` modules covered**, `0` unused, `13s`).
- Visual inspection of `Fenced charcoal yard` render (`batch51-gap1c-charcoal-yard.png`).

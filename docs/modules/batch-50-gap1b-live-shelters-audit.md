# Batch 50 — Gap 1B: Live Smithy & Bakehouse Shelters + Batch 50 V4 10-Close Audit & 25-Close Review

- **Project 66 Spec:** `[SPEC] 20x70 Gap 1` (`PVTI_lAHODy9vBc4BvnC4zhVtV78`)
- **Project 66 Draft:** `[MODULES] Batch 50 — Gap 1B: Live Smithy & Bakehouse Shelters + V4 10-Close Audit & 25-Close Review` (`PVTI_lAHODy9vBc4BvnC4zhVtXS4`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md)

## Added Live Shelters (`+4`, library total: `869`)

| Module | Category | Live `Shelters.cs` Multiplier & Medieval Silhouette |
|---|---|---|
| `workshop/hip-smithy-shelter` | `workshop` | Live smithies **`1 -> 3`**: `5×6`, `trades smith`, `sides open`, `roof hip 5`, 4 corner log posts (`I###I`) with north wind-wall + 3 south-facing chests + forge/anvil/mold/firepit, all 9 `"land": true` styles (`<= 60` logs) |
| `workshop/lean-to-smithy-shelter` | `workshop` | Live smithies **`1 -> 3`**: `7×5`, `trades smith`, `sides open`, `roof lean-to north 5`, broad sloped rustic shed roof over forge/anvil/mold/firepit, all 9 `"land": true` styles (`<= 60` logs) |
| `workshop/hip-bakehouse-shelter` | `workshop` | Live bakehouses **`1 -> 3`**: `5×5`, `trades baker`, `sides open`, `roof hip 5`, 4 corner log posts (`I###I`) square open-sided village bread-oven & quern pavilion, all 9 `"land": true` styles (`<= 60` logs) |
| `workshop/lean-to-bakehouse-shelter` | `workshop` | Live bakehouses **`1 -> 3`**: `5×5`, `trades baker`, `sides open`, `roof lean-to north 5`, sloped rustic bread-oven shed, all 9 `"land": true` styles (`<= 60` logs) |

## Validation Evidence

- `--shelters`: **PASS** (`869` modules, `351,323` block codes, **`108` bakehouses** at `3,888` places — tripled `36 -> 108`!, **`108` smithies** at `3,888` places — tripled `36 -> 108`!, `108` camp stores, `180` pens, `1,440` gardens, `36` kilns, `36` glassworks, `36` charcoal pits).
- `--making`: **PASS ALL 9/9 survival styles** (`9 × 1,008 = 9,072` shelter cases, `0` failures, `0` log-cap violations, balanced survival style distribution `89–124 / 1,000`).
- `--one --threads 6 --do level,land,used`: **PASS** (`571/571` level + `115/115` uneven = `686` recipes, **`869/869` modules covered**, `0` unused, `14s`).

## V4 10-Close Safeguard Audit (Batches 41–50)

- **`#635` safeguard (`kits/`, `modules/walls/`):** Verified `0` diffs across entire `gemini/modules` work (`65b961f..HEAD`).
- **Scope & C# isolation:** Verified `0` C# edits across `65b961f..HEAD`; zero file overlap with Codex (`038c78d`) or Gemini Core Batch 9.
- **Lock & push discipline:** Zero `dotnet build` executions under `#3 [LOCK] build`; GitHub push (`3031266`) executed strictly after explicit Ken authorization under `#2 [LOCK] push` (acquired, verified, released cleanly).
- **Project 66 `Surface` integrity (`verify-surface`):** **PASS** — `207` items with `Surface` intact (`Modules: 51`, zero missing or overwritten surfaces).

## V4 25-Close Process Review (Batches 26–50)

Per `UNIVERSAL_WORKFLOW.md`, reviewing Batches 26–50 (`781 -> 869` modules, `+88` modules, `+11` house styles -> `25` total styles = `9/9` survival + `16` regional, `686` recipes, `100%` `--do used` coverage including `#755` `Charcoal pit` restoration):

### 1. Recurring Failure Modes Observed (Batches 26–50)
- **Silent `Architect.cs` exclusion of residential rooms (`Material.Spare` + `Below.Length > 0`):** Discovered during the 20×70 live-engine audit — any `living`/`bedroom`/`hall`/`stairs` module containing `rug`, `cloth`, `flower`, `hide`, or a custom `floor` layer is silently excluded from live house generation (including RC7's `stairs/landing`, leaving `0` eligible upper landings!). Prevented permanently by our Gap 2 & Gap 3 GitHub Spec Sheets and atomic-room charter.
- **`Making.cs:159` `planks-aged-ud` & `packeddirt` `wall.corner` partial-build traps:** Caught on `lean-to-bakehouse-shelter` (`6×5` left `2 <= 3` walls at `Skip(20)` -> aged planks) and on `hip-bakehouse-shelter` / `hip-smithy-shelter` (`#####` left `5` `wall` + `3` `wall.corner` at `Skip(9)` with `7` `packeddirt` on `log-thatch`/`log-wood` -> `soil-medium-none`). Fixed permanently by sizing open camp shelters to `5×5`/`5×6`/`7×5` AND using authentic 4-corner-post timber pavilion framing (`I###I`) on hipped shelters (`0` `wall.corner` fallback collisions).
- **Duplicate `edit_file` matches on shared `y1`/`y2` endings:** Occurred in `tower.txt`, `gully.txt`, `cellar.txt`, and `workshop-trades.txt`; immediately caught by checking `Made N replacements` and prevented by always including the unique `@@category/name` header block in `Target`.
- **`tilth` cardinal-walkway rule (`walled-patch-garden`):** Every `tilth` cell must touch at least one non-tilth walkable `.` neighbor cardinally (farmers never step on tilled beds to reach another bed).

### 2. Costly Rules — Hazard Prevented & Recommendation (Owner: Ken)
| Rule / Check | Cost / Friction | Hazard Still Prevented | Proposal (for Ken's decision) |
|---|---|---|---|
| Restore `kits/` & `modules/walls/` after every `modules.py` run (`#635`) | 1 command per batch | Prevents destructive draw-gate kit overwrites | **Keep** until Core fixes `#635` (blocks Gap 5 wall kits). |
| GitHub Project 66 V4 spec cards (`Surface: Modules`) + zero local roadmaps | ~10–30s per card | Survives compaction; gives Core/Codex/Claude live visibility of Gaps 1–6 | **Keep** — proved essential for `#755`/`#730` cross-agent coordination. |
| `--shelters` + `--making` across all 9 survival styles (`9 × 1,008` cases) | ~90–120s when adding shelters/styles | Caught the `60`-log cap on `log-wood` AND the `Skip(20)` aged-plank trap on `lean-to-bakehouse-shelter` | **Keep mandatory** whenever touching `styles/` or `land: true` shelters/cottages; skip on non-survival regional workshops. |
| `--one --do level,land,used` full-library sweep | ~12–15s | Caught `#754`/`#755` `charcoal-pit` gap & guarantees `0` unused modules before every push | **Keep** before every milestone & push. |
| Active-mod scope & medieval-only atomic-room charter | Zero runtime cost | Prevents scope creep into discontinued mods (`Edge & Sinew`, etc.), modern archetypes, or monolithic whole houses | **Keep** permanently in [medieval-design-charter.md](../architecture/medieval-design-charter.md) & Project 66 Gap Specs 1–6. |

# Batch 56 — Gap 4C: Two Final Medieval Regional Styles (`claystone-ebony`, `shale-oak` -> 22 Regional / 31 Total Styles!) & Four Live NPC-Buildable Modules (Completes Priority 4 / Gap 4!)

- **Project 66 Spec:** `[SPEC] 20x70 Gap 4 — Medieval Regional House Styles Expansion (16 -> 22+ Styles)` (`PVTI_lAHODy9vBc4BvnC4zhVtWIA`, `itemId=359487616` -> **`Review` / `Awaiting: Ken`** — **COMPLETE!**)
- **Project 66 Draft:** `[MODULES] Batch 56 — Gap 4C: Claystone-Ebony, Shale-Oak, Live Living/Hallway/Stair & 3rd Charcoal Yard` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, **100% atomic combinable rooms** (`0` monolithic houses), **Polish-Test-Push-First** standard.

## Added Medieval Regional House Styles (`+2`, Regional: `20 -> 22`, Total: `29 -> 31`, Fronts: `84 -> 92`)

| Style | Primary Palette | Roofs & Ends | 4 Medieval Fronts |
|---|---|---|---|
| `styles/claystone-ebony.json` | Warm terracotta `claystone` masonry, rich dark `ebony` timber framing, `brownlight`/`tan`/`orange` daub | `fireclay`, `redclay`, `ebony` shingles, `brownclay` · `hip`, `half-hip`, `gable` (`overhang: 1`) | `claystone and ebony`, `ebony half-timber` (`wall.frame`), `terracotta ashlar`, `ebony boards` |
| `styles/shale-oak.json` | Blue-grey `shale` stonework, sturdy `oak` & weathered `aged` planks, `ash`/`brownweathered` daub | `blackclay`, `slate`, `oak` shingles, `grayclay` · `gable`, `half-hip`, `hip` (`overhang: 1`) | `shale and oak`, `weathered boards`, `framed shale` (`wall.frame`), `slate-grey ashlar` |

## Added Live NPC-Buildable Atomic Modules (`+4`, Library Total: `894`, Recipes: `698`)

| Module | Category | Live Pool Boost | Atomic Design |
|---|---|---|---|
| `living/east-gable-hearth-croft` | `living` (`ground`) | **`Handwork.Can` `bed: 0` living `3 -> 4`**, `Architect` living `31 -> 32` | `7×5`, `roof gable east 5`, pure hand-worked 4-door hearth room (`0` Spare, `0` chests), sleek east-west ridge for gutter-free wing expansion |
| `hall/east-croft-passage` | `hall` (`any`) | **`Handwork.Can` hallways `3 -> 4`** | `7×5`, `connects hallway`, `roof gable east 5`, pure hand-worked 4-door east-west breezeway on ground or upper storeys |
| `workshop/colliers-timber-yard` | `workshop` (`ground`) | **`Shelters.cs` charcoal pits `2 -> 3` (`72 -> 108` — ALL 6 shelter types now `>= 3`!)** | `11×9`, `sides yard`, `holds: {"pit": 4}`, 3-sided rough-hewn timber windbreak & tall corner marker posts with strict `>= 3`-block firebreak around central `2×2` pit and wide open east entrance |
| `stairs/hearth-stair-hall` | `stairs` (`ground`) | **`Architect` ground stairs `10 -> 11`** | `7×7`, `connects stairs`, `roof gable east 7`, `5=stairs up north must`, east-west gabled ground stair hall with hall chest, bookshelves & desk (`0` Spare) |

## Added Modular Recipes (`+3`)
- `recipes/home.txt`: `East-gable survival croft for four` (`people=4`, `private=yes` — **100% buildable today**!), `East-gable two-storey family house` (`people=5`, `private=yes`, `trade=cook`)
- `recipes/field.txt`: `Collier's windbreak charcoal yard`

## Gap 4 Completion Scorecard (Batches 46, 55 & 56)

| Diversity Dimension | Before Gap 4 (`19254d0`) | After Gap 4 (`894` modules) |
|---|---:|---:|
| Regional Medieval House Styles | `16` | **22** (`+peridotite-birch`, `+conglomerate-baldcypress`, `+phyllite-pine`, `+limestone-walnut`, `+claystone-ebony`, `+shale-oak`) — **EXCEEDS 20-VILLAGE TARGET!** |
| Total House Styles (incl. `9/9` Survival) | `25` | **31** |
| Verified Style Fronts | `68` | **92** |
| `Shelters.cs` Live Charcoal Yards | `2` (`72`) | **3 (`108`)** — **EVERY camp shelter type now has `>= 3` live variants!** |
| `Handwork.Can` Live Survival Atomic Pools | `3` living / `3` hall / `1` 1-bed / `3` 2-bed / `1` 3-bed | **4 living / 4 hall / 2 1-bed / 3 2-bed / 2 3-bed** |
| `Architect.cs` Live Regional Pools | `31` living / `10` stairs / `2` upper landings | **32 living / 11 stairs / 4 upper landings** |

## Polish-Test-First Verification Evidence (`0` Failures)
- **Style & Block Codes:** `PASS 894 modules in 36 categories and 22 styles can be read`; `PASS 475,649 block codes of the styles are in the 13,875 blocks of the game`; `PASS 92 fronts`.
- **Batch 56 Recipes, Looks, Around & Builder (All 22 Regional Styles):** `132/132` level + `198/198` looks + `242` around + `builder` (`86/88` builder-of-today, `22/22` above-ground, `0` another order of work, `East-gable survival croft for four` 100% buildable today) — **PASS**.
- **Cross-Library Contracts:** `--one --do level,land,used,variety,bare` (`583` level + `115` uneven = `698` recipes, `2,046/2,046` bare, `480/480` variety with **`0` twins & `0` nine-of-ten near-twins** across 16 villages, `894/894` modules covered) — **PASS**.
- **Live Survival Shelters (`--shelters`):** `108` kilns, `108` bakehouses, `108` smithies, `108` glassworks, **`108` charcoal pits (`72 -> 108`!)**, `108` stores, `180` pens, `1,440` gardens — **ALL PASS**.
- **Live Survival Budget (`--making`):** All `9/9` survival styles (`1–4` people — live survival builder dynamically picked and built our new `east-gable-hearth-croft` + `east-croft-passage` + new bedrooms on `taste 3`!) + `9 × 1,260 = 11,340` shelter/pen cases (`<= 60` logs) + `Making.Chosen` (`89–124 / 1,000`) — **ALL PASS**.
- **Leak & Live-Room Audits:** `deep_polish_audit.py` (`0` residential leaks), `audit_live_rooms.py` (`Shelters` charcoal `2 -> 3`; `Handwork.Can` living `3 -> 4`, hallways `3 -> 4`, 1-bed `2`, 3-bed `2`; `Architect` living `31 -> 32`, stairs `10 -> 11`, upper landings `4`).
- **Visual Inspection:** `batch56-gap4c-styles-live-complete-sheet.png` inspected at high resolution.
- **Guards:** `git diff --check` exit `0`; `0` `.cs` / `#635` diffs since `65b961f`.

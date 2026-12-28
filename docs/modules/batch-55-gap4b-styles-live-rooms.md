# Batch 55 — Gap 4B: Two New Medieval Regional House Styles (`phyllite-pine`, `limestone-walnut` -> 20 Regional Styles) & Four Live-Buildable Atomic Rooms

- **Project 66 Spec:** `[SPEC] 20x70 Gap 4 — Medieval Regional House Styles Expansion (16 -> 22+ Styles)` (`PVTI_lAHODy9vBc4BvnC4zhVtWIA`, `itemId=359487616`, `In Progress`)
- **Project 66 Draft:** `[MODULES] Batch 55 — Gap 4B: Phyllite-Pine, Limestone-Walnut & Live Upper Landings / Survival Bedrooms` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, **100% atomic combinable rooms** (`0` monolithic houses), **Polish-Test-Push-First** standard.

## Added Medieval Regional House Styles (`+2`, Regional: `18 -> 20`, Total: `27 -> 29`, Fronts: `76 -> 84`)

| Style | Primary Palette | Roofs & Ends | 4 Medieval Fronts |
|---|---|---|---|
| `styles/phyllite-pine.json` | Silvery-grey mountain `phyllite` masonry, warm resinous `pine` boards, `ash`/`blue` daub | `pine` shingles, `slate`, `grayclay`, `sod` · `gable`, `gable`, `half-hip` (`overhang: 1`) | `phyllite and pine`, `silver phyllite`, `framed pine` (`wall.frame`), `ash daub` |
| `styles/limestone-walnut.json` | Cream abbey `limestone` ashlar & lime `plaster`, contrasting dark `walnut` half-timber | `slate`, `walnut` shingles, `redclay`, `blackclay` · `gable`, `half-hip`, `hip` (`overhang: 1`) | `abbey limestone`, `walnut half-timber` (`wall.frame`), `limestone ashlar`, `warm limewash` |

## Added Live NPC-Buildable Atomic Modules (`+4`, Library Total: `890`, Recipes: `695`)

| Module | Category | Live Pool Boost | Atomic Design |
|---|---|---|---|
| `stairs/solar-upper-landing` | `stairs` (`upper`) | **`Architect` upper landings `2 -> 4`** | `7×7`, `connects landing`, `roof gable east 7`, `4=stairs down south must`, stairwell balustrade, twin bookcases, chest & reading desk, **zero `Material.Spare`** |
| `stairs/broad-loft-landing` | `stairs` (`upper`) | **`Architect` upper landings `2 -> 4`** | `7×7`, `connects landing`, `roof hip 7`, `4=stairs down south must`, hipped study landing with 4 upper doors, twin bookshelves, linen chest & desk, **zero `Material.Spare`** |
| `bedroom/nook-croft-bedroom` | `bedroom` (`any`) | **`Handwork.Can` 1-bed `1 -> 2` (DOUBLED!)** | `5×5`, `roof gable east 5`, pure hand-worked 1-bed survival & regional wing (`0` Spare, `0` chests/lamps), east-west ridge joins north-south halls with zero roof gutters |
| `bedroom/gabled-bunk-croft` | `bedroom` (`any`) | **`Handwork.Can` 3-bed `1 -> 2` (DOUBLED!)** | `7×7`, `roof gable north 7`, pure hand-worked 3-bed survival & regional wing (`0` Spare, `0` chests/lamps), roomy square 3-bed layout on either storey |

## Added Modular Recipes (`+3`, `recipes/home.txt`)
1. `Cross-gabled two-storey solar house` (`people=5`, `private=yes`, `trade=cook`)
2. `Broad gallery manor house` (`people=5`, `private=yes`, `trade=cook`)
3. `Hipped survival croft for four` (`people=4`, `private=yes` — **100% buildable today** by live survival builders!)

## Polish-Test-First Verification Evidence (`0` Failures)
- **Style & Block Codes:** `PASS 890 modules in 36 categories and 20 styles can be read`; `PASS 434,534 block codes of the styles are in the 13,875 blocks of the game`; `PASS 84 fronts`.
- **New Recipes, Looks, Around & Builder (All 20 Regional Styles):** `120/120` level + `180/180` looks + `254` around + `builder` (`116/120` builder-of-today, `0` another order of work, `Hipped survival croft for four` 100% buildable today) — **PASS**.
- **Cross-Library Contracts:** `--one --do level,land,used,variety,bare` (`580` level + `115` uneven = `695` recipes, `1,860/1,860` bare, `480/480` variety with **`0` twins & `0` nine-of-ten near-twins** across 16 villages, `890/890` modules covered) — **PASS**.
- **Live Survival Budget (`--making`):** All `9/9` survival styles (`1–4` people) + `9 × 1,218 = 10,962` shelter/pen cases (`<= 60` logs) + `Making.Chosen` (`89–124 / 1,000`) — **ALL PASS**.
- **Leak & Live-Room Audits:** `deep_polish_audit.py` (`0` residential leaks), `audit_live_rooms.py` (`Architect` upper landings `2 -> 4`, `Handwork.Can` 1-bed `1 -> 2`, `Handwork.Can` 3-bed `1 -> 2`).
- **Visual Inspection:** `batch55-gap4b-styles-live-rooms-sheet.png` inspected at high resolution.
- **Guards:** `git diff --check` exit `0`; `0` `.cs` / `#635` diffs since `65b961f`.

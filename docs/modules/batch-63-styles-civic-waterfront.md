# Batch 63 — 2 Medieval Regional Styles (`limestone-thatch`, `conglomerate-kapok`), Live Hearth Halls, Pillory Green & Caravel Slipway

- **Project 66 Draft:** `[MODULES] Batch 63 — 2 Regional Styles (limestone-thatch & conglomerate-kapok), Live Hearth Halls, Pillory Green & Caravel Slipway` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, active 4-mod scope (Kin & Craft, RopeWerks, Horizons & Hulls), **100% atomic residential rooms**, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Medieval Regional House Styles (`+2`, Regional Styles: `28`, Total Styles: `37`, Fronts: `116`)

| Style | Vernacular Palette | 4 Distinct Fronts |
|---|---|---|
| `styles/limestone-thatch.json` | Honey Cotswold limestone ashlar, cream lime plaster & yellow daub framed in oak under weathered `agedthatch` / thatch / tan clay roofs | `cotswold stone`, `cream plaster`, `oak half-timber` (`frame [3,4]`), `honey daub` |
| `styles/conglomerate-kapok.json` | River-stone conglomerate masonry, rosy-ochre stucco & rich dark kapok timber under `tanclay` / brown clay / bamboo tile roofs | `riverport stucco`, `kapok half-timber` (`frame [3,4]`), `conglomerate ashlar`, `kapok weatherboard` |

## Added Modules (`+4`, Library Total: `922`, Recipes: `727`)

| Module | Live Pool / Companion Mod | Footprint & Medieval Design |
|---|---|---|
| `living/gable-long-croft` | `Handwork.Can` living `4 -> 5` | `7×9`, `all\|ground`, `bed: 0`, `roof gable north 7`, pure hand-worked hearth longhouse with central ridge firepit & 4 doorways |
| `living/chimney-parlour-hall` | Regional `Architect.cs` hipped living hall | `7×7`, `all\|ground`, `bed: 0`, `roof hip 7`, zero `Spare`, `chest: 2`, north stone chimney hearth, dining bench, bookcase, herb planter & 4 doorways |
| `outdoors/village-stocks-green` | Medieval civic park landmark | `11×11`, `sides yard`, `covered`, `cap hip 4-6,4-6 4`, cobbled town-crier green with hip-roofed notice pavilion, timber pillory rails, twin oak trees, benches & corner lanterns |
| `gully/caravel-careening-slip` | Horizons & Hulls + RopeWerks (`carpenter ropemaker`) | `9×11`, `land=bay`, enclosed shore pitch-and-oakum tackle shed opening onto twin careening piers over water beneath triple overhead hoist beams |

## Added Recipes (`+4`)
1. `North-gable survival longhouse for four` (`recipes/home.txt`)
2. `Hipped parlour manor with buttery` (`recipes/home.txt`)
3. `Medieval village pillory and notice green` (`recipes/outdoors.txt`)
4. `Caravel careening and caulking slipway` (`recipes/gully.txt`)

## Polish-Test-First Verification Evidence
- **Live Pool & Leak Audit (`audit_live_rooms.py`):** Confirmed `Handwork.Can` living halls `4 -> 5` (`living/gable-long-croft`), `Architect.cs` living halls `32 -> 34` (`+gable-long-croft`, `+chimney-parlour-hall`), `0` residential leaks.
- **Targeted Gate (`modules.exe --only "..." --do level,land,looks,around,builder,cross --threads 6`):**
  - `PASS 922 modules in 36 categories and 28 styles can be read` (**`599,198` block codes**, **`116` fronts** verified)
  - `PASS 168/168 level buildings` + `PASS 56/56 uneven waterfront buildings` (`caravel-careening-slip`) across all 28 regional styles (`PASS 252 looks`)
  - **`PASS 122/122 today's builder (0 ladder, 0 another order of work)`** + `56/56` civic/waterfront builder (`0 ladder, 0 another order of work`).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 611 level + 116 uneven + 2,660 bare + 480 variety (0 twins, live 16-village home diversity UP to 214 modules!) + every module used`.
- **Live Survival Builder (`modules.exe --making --threads 6`):**
  - **100% PASS** across all 9 survival styles (`9 × 1,260 = 11,340` cases, balanced `89–124 / 1,000`, zero failures).
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `limestone-thatch` and `conglomerate-kapok` (`batch63-styles-civic-waterfront-sheet.png`) — authentic Cotswold aged-thatch and riverport kapok/stucco palettes, zero roof gutters, crisp careening slipway over water.

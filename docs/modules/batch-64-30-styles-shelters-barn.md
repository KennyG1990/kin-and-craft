# Batch 64 — 30 Regional Styles Milestone (`chalk-oak`, `sandstone-walnut`), Live Shelters Field/Pen, Atlas Milestone Post & Abbey Tithe Barn

- **Project 66 Draft:** `[MODULES] Batch 64 — 30 Regional Styles Milestone (chalk-oak & sandstone-walnut), Live Shelters Field/Pen, Atlas Milestone Post & Abbey Tithe Barn` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, active 4-mod scope (Kin & Craft + Atlas Core), live survival `Shelters.cs` expansion, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Medieval Regional House Styles (`+2`, Regional Styles: **`30`**, Total Styles: **`39`**, Fronts: **`124`**)

| Style | Vernacular Palette | 4 Distinct Fronts |
|---|---|---|
| `styles/chalk-oak.json` | Bright whitewashed lime plaster over pale chalk masonry framed in golden Tudor oak beneath `redclay`, `brownclay` or oak shingle roofs | `tudor chalk` (`frame [3,4]`), `whitewashed shire`, `chalk and brick`, `oak gable boards` |
| `styles/sandstone-walnut.json` | Warm golden sandstone ashlar masonry & cream burgher plaster contrasted with dark walnut half-timber under `brownclay`, `blackclay` or walnut roofs | `guild sandstone`, `walnut half-timber` (`frame [3,4]`), `burgher plaster`, `dark walnut boards` |

## Added Modules (`+4`, Library Total: `926`, Recipes: `731`)

| Module | Live Pool / Companion Mod | Footprint & Medieval Design |
|---|---|---|
| `field/twin-furrow-field` | Live `Shelters.cs` grain field (`4 -> 5`) | `11×9`, `24` tilled beds in twin 2-wide north-south furrows behind a fenced harvest yard and east gate (`<= 60` logs) |
| `pen/timber-byre-pen` | Live `Shelters.cs` livestock pen (`5 -> 6`, **`180 -> 216`** camp pens!) | `11×9`, `keeps sheep goat deer`, fenced livestock run with central hip-roofed timber hay-byre canopy (`cap hip 2-5,2-6 3`) over the manger, east gate & feed chest |
| `outpost/atlas-milestone-post` | Atlas Core (`trades guard builder`, `guard 9 -> 10`) | `9×7`, `underfoot stone`, `edge stone`, `roof gable east 7`, single-storey stone road-warden milestone post with hearth, waystone display, survey bookcase, 3 weapon racks & chests — **100% buildable today** |
| `barn/medieval-tithe-barn` | Medieval rural landmark | `11×10`, `cap gable north 0-10,0-8 4 #`, monumental stone-and-timber abbey tithe barn with drive-through stone threshing floor, grain vessels, stacked hay mows, steward desk & chests |

## Added Recipes (`+4`)
1. `Twin-furrow village grain field` (`recipes/field.txt`)
2. `Hipped timber byre livestock pen` (`recipes/pen.txt`)
3. `Atlas Core stone milestone waypost` (`recipes/outpost.txt`, `trade=guard`)
4. `Medieval abbey tithe barn` (`recipes/barn.txt`)

## Polish-Test-First Verification Evidence
- **Survival Shelters Gate (`modules.exe --shelters --threads 6` — 100% PASS):**
  - **`PASS 216 pens for a camp can be built, at 7,776 places`** (`180 -> 216` live camp pens via `pen/timber-byre-pen`!)
  - **`PASS 1,584 gardens for a camp can be built, at 14,256 places`** (`1,440 -> 1,584` live camp fields/gardens via `field/twin-furrow-field`!)
  - `108` kilns / bakehouses / smithies / glassworks / charcoal pits / stores (`3,888` places each).
- **Targeted Gate (`modules.exe --only "..." --do level,looks,around,builder,fields,herds --threads 6`):**
  - `PASS 926 modules in 36 categories and 30 styles can be read` (**`640,466` block codes**, **`124` fronts** verified)
  - `PASS 240/240 level`, `PASS 16/16 herds` (`43` ground blocks, zero escapes), `PASS 16/16 fields` (`0` hare entry), `PASS 360 looks`
  - **`PASS 180/180 today's builder (0 ladder, 0 another order of work)`** (`3/4` buildable today) + `30/30` tithe barn builder (`0` ladder, `0` stuck).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 615 level + 116 uneven + bare + variety + every module used`.
- **Live Survival Builder (`modules.exe --making --threads 6`):**
  - **100% PASS** across all 9 survival styles (`9 × 1,344 = 12,096` cases — expanded from `1,260 -> 1,344` per style as `timber-byre-pen` and `twin-furrow-field` entered the live survival matrix!).
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `chalk-oak` and `sandstone-walnut` (`batch64-30-styles-shelters-barn-sheet.png`) — crisp white-chalk/red-clay waypost, monumental sandstone/walnut abbey tithe barn, clean hipped livestock byre and twin-furrow grain field, zero defects.

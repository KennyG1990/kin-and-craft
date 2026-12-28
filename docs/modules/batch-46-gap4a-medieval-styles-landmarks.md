# Batch 46 — Gap 4A: Two New Medieval Regional House Styles (`peridotite-birch`, `conglomerate-baldcypress`) & Four Medieval Civic / Miller Landmarks

- **Project 66 Spec:** `[SPEC] 20x70 Gap 4 — Medieval Regional House Styles Expansion (16 -> 22+ Styles)` (`PVTI_lAHODy9vBc4BvnC4zhVtWIA`, `itemId=359487616`, `In Progress`)
- **Project 66 Draft:** `[MODULES] Batch 46 — Medieval Market Cross, Archery Butts, Pilgrim Shrine, Post-Mill & Two Medieval Regional Styles` (`PVTI_lAHODy9vBc4BvnC4zhVs5H4`, `itemId=359457918`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, zero monolithic houses.

## Added Medieval Regional House Styles (`+2`, Regional: `16 -> 18`, Total: `25 -> 27`, Fronts: `68 -> 76`)

| Style | Primary Palette | Roofs & Ends | 4 Medieval Fronts |
|---|---|---|---|
| `styles/peridotite-birch.json` | Olive-green `peridotite` stone masonry, pale silvery `birch` timber, sage `green`/`ash` daub | `birch` shingles, `slate`, `sod`, `agedthatch` · `gable`, `half-hip`, `hip` (`overhang: 1`) | `peridotite and birch`, `sage daub`, `framed birch` (`wall.frame`), `birch logs` |
| `styles/conglomerate-baldcypress.json` | Warm pebbled `conglomerate` stone, honey-amber `baldcypress` boards, `browngolden`/`brownlight` daub | `baldcypress` shingles, `tanclay`, `brownclay`, `aged` · `hip`, `half-hip`, `gable` (`overhang: 1`) | `river conglomerate`, `cypress half-timber` (`wall.frame`), `pebble ashlar`, `cypress weatherboard` |

## Added Medieval Civic & Miller Modules (`+4`, Library Total: `886`, Recipes: `692`)

| Module | Category | Footprint & Silhouette |
|---|---|---|
| `outdoors/market-cross-square` | `outdoors` | `11×11`, `sides yard`, `covered`, `cap hip 4-6,4-6 4`, stepped stone market cross with glowing lantern beneath a 4-post timber canopy, corner trader tables, benches, barrels & lamp posts, 4 cardinal cobbled crossroads |
| `outdoors/archery-butts-green` | `outdoors` | `11×11`, `sides yard`, `covered`, twin hip-roofed east shooting pavilions (`cap hip 7-9,1-3 3` & `7-9,7-9 3`), twin west stacked straw-and-stone target butts with safety rails, fletching benches & arrow barrels (pairs with Kin & Craft guard profession) |
| `outdoors/pilgrim-shrine-garden` | `outdoors` | `11×11`, `sides yard`, `covered`, `cap hip 4-6,4-6 4`, central wayside timber shrine canopy over lantern-lit stone offering plinth, twin leafy oak trees, drystone corner walls, lavender/cornflower beds & pilgrim benches |
| `workshop/medieval-post-mill` | `workshop` | `7×9`, `trades miller`, `high 10`, `roof gable north 7 from=0,0 to=6,6`, square timber-framed medieval post-windmill with working Vintage Story `Mills.cs` power train (`Q` quern -> `│` vertical spindle -> `╬` bevel gear -> `═` windshaft -> `✳` 4-sail rotor sweeping clear of the south gable) |

## Added Recipes (`+5`)
- `recipes/outdoors.txt`: `Medieval market cross square`, `Village archery butts green`, `Wayside pilgrim shrine garden`
- `recipes/workshop-trades.txt`: `Medieval timber post-mill` (`trade=miller`), `Medieval post-mill with grain store` (`trade=miller land=gentle-slope`)

## Validation Evidence
- **Style & Block Verification:** `PASS 886 modules in 36 categories and 18 styles can be read`; `PASS 393,402 block codes of the styles are in the 13,875 blocks of the game, with the faces that the check counts on`; `PASS the builder looks for the blocks of the 76 fronts, not for those of the plain style`.
- **New Recipes & Looks (All 18 Styles):** `180/180` level + `36/36` uneven + `270/270` looks + `226` around + `builder` (`0` stuck blocks on `market-cross-square` after moving shrine lantern to `y2`) — **PASS**.
- **Cross-Library Contracts:** `ways` (`45,212/45,212` pairs + `6` broken), `bare` (`1,674/1,674`), `wrong` (`176 + 1,415`), `variety` (`480/480` buildings in `16` villages, **`0` twins and `0` nine-of-ten near-twins** in `6,960` pairs!), `--one --do level,land,used` (`577` level + `115` uneven = `692` recipes, `886/886` modules covered), `--shelters` — **ALL PASS**.
- **Visual Inspection:** `batch46-gap4a-styles-landmarks-sheet.png` inspected at high resolution (`market-cross-square`, `archery-butts-green`, `pilgrim-shrine-garden`, `medieval-post-mill`, plus side-by-side `peridotite-birch` vs `conglomerate-baldcypress` on `Stone hearth hall family house`).
- **Guards:** `git diff --check` exit `0`; `0` `.cs` / `#635` diffs since `65b961f`.

# Batch 43 — Medieval Village Parks, Well-Greens, Stone Fountains & Cloister Gardens

- **Project 66 Draft:** `[MODULES] Batch 43 — Medieval Village Parks, Well-Greens, Stone Fountains & Cloister Gardens` (`PVTI_lAHODy9vBc4BvnC4zhVsYNM`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md)

## Added Modules (`+4`, library total: `853`)

| Module | Category | Footprint & Medieval Features |
|---|---|---|
| `outdoors/village-well-green` | `outdoors` | `13×13`, `sides yard`, `covered`, `high 6`, hip-roofed timber wellhouse (`cap hip 4-8,4-8 3`) over a stone well curb, two leafy oak trees (`trunk` + `hedge` canopies), benches, flower planters, barrels & cobbled crossroads |
| `outdoors/tiered-fountain-park` | `outdoors` | `11×11`, `sides yard`, `high 4`, grand 5×5 stone fountain pool with a tiered central lantern column, 4 lavender/cornflower parterres, 8 benches & 4 tall corner stone lantern pillars |
| `outdoors/duck-pond-park` | `outdoors` | `11×11`, `sides yard`, `high 4`, natural village duck pond crossed by a railed arched timber footbridge, framed by weeping oak trees, lakeside benches, wildflowers & lantern posts |
| `outdoors/cloister-herb-park` | `outdoors` | `11×11`, `sides yard`, `high 5`, walled drystone cloister garden with 4 arched timber lantern gateways, 4 symmetrical herb/flower beds, clipped corner hedges, quiet benches & a central stone sundial plinth |

## Added Recipes (`+5`, library total: `673`)

1. **Medieval village well-green** — `village-well-green`
2. **Tiered stone fountain park** — `tiered-fountain-park`
3. **Village duck pond park** — `duck-pond-park`
4. **Walled cloister herb park** — `cloister-herb-park`
5. **Medieval park and well promenade** — `tiered-fountain-park` + `path-straight` + `village-well-green` + `path-straight` + `cloister-herb-park`

## Validation Evidence

- `.\tests\modules\bin\Release\net10.0\modules.exe --threads 6 --only "Medieval village well-green|Tiered stone fountain park|Village duck pond park|Walled cloister herb park|Medieval park and well promenade" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** `853` modules in `36` categories and `16` regional styles (`351,323` verified block codes).
  - **PASS** `160/160` level-ground builds (`5` recipes × `16` styles × `4` directions).
  - **PASS** `176/176` wrong-example rejections, `240/240` procedural-look builds (`--do looks`), `80/80` above-ground builder checks (`0` ladders).
- Visual inspection of `batch43-medieval-parks-sheet.png` verified oak canopies, roofed timber wellhouse, 5×5 tiered fountain basin, arched duck-pond footbridge with handrails, cloister gateways, and interconnected medieval park promenade.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).

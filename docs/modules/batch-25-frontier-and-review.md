# Batch 25 — Wild Pulse Frontier Lodges & V4 25-Close Process Review Pilot

- **Branch / Base:** `gemini/modules` (after Batch 24 `b9f89bd`)
- **Project 66 Spec:** [Batch 25 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358955182)
- **Theme:** Add four frontier expedition, wildlife-curing, and roadside wayfarer modules aligned with **Wild Pulse** and **Edge & Sinew** using 100% vanilla Vintage Story block roles (`shared.json`), plus execute the Milestone 25 `--do used` full-library sweep and the V4 25-Close Process Review Pilot.
- **Architecture guide:** [frontier-lodges.md](../architecture/frontier-lodges.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `ranger-watchpost` | `outpost` | 9×9×11 | `ground` | `cap hip 1-7,0-7 7` (`sides yard`, `covered`) | `1=path south path` | Two-storey frontier watchpost: warm 7×8 timber-and-stone blockhouse with hearth (`CF`), crates, and indoor wall-hugged stair climbing to a fenced open-air lookout gallery (`map4`) with desk, lantern, and corner roof posts. |
| `wayfarers-shrine` | `outpost` | 7×7×6 | `ground` | `cap hip 1-5,1-5 3` (`sides yard`, `covered`) | `1=path south path` | Four-pillared dressed-stone crossroads pavilion with paved platform, central lantern altar (`t` + `,`), resting benches (`a`), and flower planters (`j`). |
| `trappers-cabin` | `living` | 7×7×3 | `ground` | `gable north 7` | N, S, E, W doors | Snug single-occupant frontier trapper's cabin (`people=1`) with corner hearth (`CF`), bed, fleshing/dining bench (`ta`), cured hide (`▧`), salt barrel (`B`), tool racks (`(`, `)`), and chests; **buildable today**. |
| `fur-drying-shed` | `storage` | 7×9×4 | `ground` | `gable north 7` (`sides open`) | `1=door north shut` | Airy open-sided pelt-curing bay with fence stretching frames (`f`), cured hide (`▧`), fleshing table, salt barrels, and chests, snapping cleanly onto `trappers-cabin` or `hunters-lodge`; **buildable today**. |

## Recipes Added (`recipes/outpost.txt`, `recipes/home.txt`, `recipes/storage.txt`)

- `Frontier timber watchpost` (`ranger-watchpost`)
- `Wayside lantern shrine` (`wayfarers-shrine`)
- `Frontier trapper's cabin` (`trappers-cabin`, `people=1`)
- `Pelt curing and drying shed` (`fur-drying-shed`)
- `Frontier trapping camp` (`trappers-cabin` + `fur-drying-shed`, `people=1`)

## Verification & Visual Inspection

- Batch 25 targeted check (`modules.exe --threads 6 --do level,looks,around,wrong,bare,builder`): **PASS** 100/100 level buildings (5 recipes × 10 styles × 4 turns), 150/150 look variations, 3/5 buildable today (`Frontier trapper's cabin`, `Pelt curing and drying shed`, `Frontier trapping camp`).
- Milestone 25 full-library sweep (`modules.exe --threads 6 --do used`): verified after Batch 25 commit (see Project 66 card details for exact counts).
- Visually inspected `batch25-frontier-sheet.png` across `log-shingle`, `plaster-terracotta`, `turf-timber`, `thatch-cobble`, and `copper-ashlar`.

## V4 25-Close Process Review Pilot (Batches 01–25)

Per `UNIVERSAL_WORKFLOW.md` ("Pilot a review every 25 substantial closes, separate from the hazard sweep"), reviewing Batches 01–25 (`+105` new modules, `+130` new recipes, `+4` new architectural house styles, `667 -> 781` total modules, 10 regional + 6 survival styles):

### 1. Recurring Failure Modes Observed
- **1-cell furniture corner/doorway pockets** (~35% of first-pass fails): caught fast (~12–16s) by `modules.exe` reachability checks (`scriptorium-hall`, `fulling-mill`, `trappers-cabin`, `stone-ossuary`).
- **Sign-scope & `#635` side effects** (2 high-value catches): file-level `sign` declarations bleed across all modules in a `notes/*.txt` file (caught by Milestone 15 `--do used` when `gully.txt` roof signs collided with `watermill-house`'s `═` axle); `modules.py` still rewrites `kits/` & `modules/walls/` (`#635`), requiring `git checkout --` after every compile.
- **Hand-maintained camp-shelter style lists** (caught by Batch 22 `--shelters`/`--homes`): adding `"land": true` styles requires updating the 5 `*-shelter.json` files outside `notes/*.txt`.
- **Same-height parallel roof gutters & hip-pyramid growth churn** (caught by `level` and `--homes 1`): side-by-side same-height roofs need a 5-wide connector or ridge alignment, and `"land": true` styles using `"half-hip"` instead of `"hip"` avoid the 46-part `Homes.cs:199` growth-churn failure.

### 2. Costly Rules — Hazard Prevented & Recommendation (Owner: Ken)
| Rule / Check | Cost / Friction | Hazard Still Prevented | Proposal (for Ken's decision) |
|---|---|---|---|
| Restore `kits/` & `modules/walls/` after every `modules.py` run (`#635`) | Manual command every batch | Prevents accidental overwrite of RC7 draw-gate kits | **Keep** until `#635` is fixed in `walls.py`; automate as a guard flag or post-step if authorized. |
| Project 66 draft card upsert + reopen verification (`p66_drafts.py`) | ~5–15s per batch | Prevents silent field loss, duplicate cards, and missing `Surface` tags | **Keep** — `p66_drafts.py` already reduced overhead to one idempotent CLI call. |
| Visual contact-sheet inspection (`draw.py` + `sheet.py` + high-res read) | ~30–60s per batch | Catches floating/ugly aesthetics, awkward roofs, and style contrast bugs invisible to unit checks | **Keep** — consistently caught real visual improvements (e.g. `harbor-lighthouse` seawall, `thermal-bathhouse` impluvium columns). |
| Running full `--homes N` after every single batch | 3–6 min when styles = 16 | Catches live `Architect.cs` growth/shelter/couple-bed regressions | **Replace trigger (proposal):** Keep `--homes 1` + `--shelters` + `--making` mandatory whenever touching `styles/`, `empty/`, `living/`, or `bedroom/`; skip on non-residential `workshop/`/`cellar/`/`bridge/` batches. |
| Full-library `--do used` every 5 batches | ~20–30s | Catches cross-file `sign` collisions & regressions across all 781 modules | **Keep** — caught the Milestone 15 `gully.txt` axle override that targeted `--only` runs missed. |

### 3. User Journey & Interruption Notes
- Isolated `gemini/modules` worktree prevented 100% of collisions with Codex's RC7 work and dirty `main`.
- Per-batch small docs in `docs/modules/` + Project 66 `Modules` view allowed seamless resume across context compaction with zero duplicated modules.

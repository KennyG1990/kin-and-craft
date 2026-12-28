# Batch 54 — Gap 3B: Zero-Rug `Architect.cs`-Eligible Upper Landings & Medieval Timber Stairs (Completes Priority 3 / Gap 3)

- **Project 66 Spec:** `[SPEC] 20x70 Gap 3` (`PVTI_lAHODy9vBc4BvnC4zhVtWFM` -> `Review` / `Awaiting: Ken`)
- **Project 66 Draft:** `[MODULES] Batch 54 — Gap 3B: Zero-Rug Architect-Eligible Upper Landings & Medieval Timber Stairs` (`PVTI_lAHODy9vBc4BvnC4zhVtq74`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — **100% Atomic Combinable Modules (ZERO monolithic whole houses, ZERO `Material.Spare` props)**

## Added `Architect.cs`-Eligible Upper Landings & Stairs (`+4`, library total: `890`, recipes: `699`)

| Module | Category | Storey | Live `Architect.cs` Breakthrough & Medieval Silhouette |
|---|---|---|---|
| `stairs/gallery-landing` | `stairs` | `upper` | **Unlocks `Architect.cs` upstairs landings (`0 -> 2`!)**: `7×7`, `connects landing`, `roof gable north 7`, `4=stairs down south must`, timber stairwell balustrade, bookshelves, reading desk, oil lamp, **ZERO `r` rugs / ZERO `Material.Spare`!** |
| `stairs/hip-loft-landing` | `stairs` | `upper` | **Unlocks `Architect.cs` upstairs landings (`0 -> 2`!)**: `7×7`, `connects landing`, `roof hip 7`, `4=stairs down south must`, hipped two-storey landing with balustrade, linen chest, bench, bookshelf & oil lamp, **ZERO `r` rugs / ZERO `Material.Spare`!** |
| `stairs/oak-stair-hall` | `stairs` | `ground` | **Boosts `Architect.cs` stairs (`8 -> 10`)**: `7×7`, `connects stairs`, `5=stairs up north must`, ground-floor oak stair hall with coat chest, clay vessel, bookshelf, reading bench & lamp |
| `stairs/hip-stair-tower` | `stairs` | `ground` | **Boosts `Architect.cs` stairs (`8 -> 10`)**: `5×7`, `high 8`, `connects stairs`, `roof hip 5`, compact hip-roofed switchback timber stair tower with ground + upper gallery doors and under-stair chest & barrel |

## Added Modular Two-Storey Recipes (`+3`, `recipes/home.txt`)

1. **Two-storey gallery family house** (`people=5`, `private=yes`, `trade=cook`) — `oak-stair-hall` + `farm-kitchen` + `single-chamber` + `gallery-landing` + `triple-chamber` + `single-chamber`
2. **Hipped two-storey loft house** (`people=3`, `private=yes`, `trade=cook`) — `oak-stair-hall` + `farm-kitchen` + `hip-loft-landing` + `triple-chamber`
3. **Hipped stair tower family house** (`people=2`, `private=yes`) — `hip-stair-tower` + `stone-hearth-hall` + `single-chamber` (ground) + `single-chamber` (upper)

## Gap 3 Completion Scorecard (Batches 53 + 54)

| Live `Architect.cs` Regional Residential Pool | Baseline (Before Gap 3) | After Gap 3 (`890` modules) |
|---|---:|---:|
| Regional atomic living rooms (`bed: 0`, zero Spare) | `24` (after Gap 2) | **26** (`+stone-hearth-hall`, `+timber-inglenook`) |
| Regional atomic bedrooms (`storey: any`, zero Spare) | — | **`+single-chamber` (1-bed), `+triple-chamber` (3-bed)** |
| `Architect.cs` ground stairs (`connects stairs`) | `8` | **10** (`+oak-stair-hall`, `+hip-stair-tower`) |
| `Architect.cs` upper landings (`connects landing`, zero rugs!) | **0** | **2** (`+gallery-landing`, `+hip-loft-landing`) — **FIRST TIME UNLOCKED!** |

## Validation Evidence

- Live `Architect.cs` room audit: **`Architect` upper landings: `0 -> 2` (`stairs/gallery-landing`, `stairs/hip-loft-landing`) — unlocked for the first time**, **`Architect` ground stairs: `8 -> 10` (`+oak-stair-hall`, `+hip-stair-tower`)**.
- `--threads 6 --only "Two-storey gallery" / "Hipped two-storey loft" / "Hipped stair tower" --do level,looks,around,wrong,bare,builder`: **PASS** (`32/32` × 3 = `96/96` level, `48/48` × 3 = `144/144` looks, `92/96` buildable today including **`32/32` buildable today** on `Hipped two-storey loft house`).
- `--one --threads 6 --do level,land,used`: **PASS** (`890/890` modules covered across `584` level + `115` uneven = `699` recipes, `0` unused, `10s`).
- Visual inspection of `batch54-gap3b-upper-landings-sheet.png`.

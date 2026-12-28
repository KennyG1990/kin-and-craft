# Batch 53 — Gap 3A: `Architect.cs`-Eligible Atomic Regional Living Rooms & Bedrooms

- **Project 66 Spec:** `[SPEC] 20x70 Gap 3` (`PVTI_lAHODy9vBc4BvnC4zhVtWFM`, `In Progress`)
- **Project 66 Draft:** `[MODULES] Batch 53 — Gap 3A: Architect-Eligible Atomic Regional Living Rooms & Bedrooms` (`PVTI_lAHODy9vBc4BvnC4zhVtq30`, `Surface: Modules`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — **100% Atomic Combinable Rooms (ZERO monolithic whole houses, ZERO `Material.Spare` props, ZERO `floor` layer)**

## Added `Architect.cs`-Eligible Atomic Regional Modules (`+4`, library total: `886`, recipes: `696`)

| Module | Category | Storey | Live `Architect.cs` Role & Medieval Silhouette |
|---|---|---|---|
| `living/stone-hearth-hall` | `living` | `ground` | Regional living hall (`bed: 0, firepit: 1, chest: 2`): `9×7` east-west gable (`gable east 7`), north-wall chimney & hearth, dining table/chairs, bookshelf, vessels, twin chests, 4 doorways (`N/S/E/W`) |
| `living/timber-inglenook` | `living` | `ground` | Regional living hall (`bed: 0, firepit: 1, chest: 2`): `7×9` north-south gable (`gable north 7`), west-wall inglenook chimney & hearth, hanging shelf over barrel, dining corner, twin chests, 4 doorways (`N/S/E/W`) |
| `bedroom/single-chamber` | `bedroom` | `any` | Regional 1-bed chamber (`bed: 1, chest: 1`, zero rugs/Spare props): `7×5` east-west gable (`gable east 5`), desk/chair, bookshelf, chest, 3 doorways (`N/S/W`), ground or upper storey |
| `bedroom/triple-chamber` | `bedroom` | `any` | Regional 3-bed chamber (`bed: 3, chest: 1`, side-by-side double bed `bb`/`""` + 3rd bed, zero rugs/Spare props): `7×7` north-south gable (`gable north 7`), bookshelf, table/chair, chest, 3 doorways (`N/S/W`), ground or upper storey |

## Added Modular Multi-Room Recipes (`+2`, `recipes/home.txt`)

1. **Stone hearth hall family house** (`people=4`, `private=yes`) — `stone-hearth-hall` + `triple-chamber` + `single-chamber`
2. **Inglenook hall family house** (`people=4`, `private=yes`) — `timber-inglenook` + `triple-chamber` + `single-chamber~`

## Validation Evidence

- Live `Architect.cs` room audit: **`Architect` regional living rooms (`bed: 0`): `24 -> 26`** (`+stone-hearth-hall`, `+timber-inglenook`), plus `single-chamber` (`bed: 1, chest: 1, storey: any`) and `triple-chamber` (`bed: 3, chest: 1, storey: any`, zero Spare props).
- `--threads 6 --only "Stone hearth hall" / "Inglenook hall" --do level,looks,around,wrong,bare,builder`: **PASS** (`32/32` + `32/32` level, `48/48` + `48/48` looks, `225` verandas, `32/32` + `32/32` buildable today — **`2/2` modular regional recipes buildable today**).
- `--one --threads 6 --do level,land,used`: **PASS** (`886/886` modules covered across `581` level + `115` uneven = `696` recipes, `0` unused, `13s`).
- Visual inspection of `batch53-gap3a-regional-rooms-sheet.png`.

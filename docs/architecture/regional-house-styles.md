# Regional House Styles & Survival Cottages (Batch 22)

A village's architectural identity comes from the product of **floorplan modules × architectural styles × look variations (`fronts`, `ends`, `vary`)**. Expanding both sides multiplies uniqueness across the entire library at once.

## New Survival (`"land": true`) Styles

Expanding the early-settlement set from 4 to 6 hand-built styles (all verified by `modules.exe --making` and `--houses`):

1. **`laid-logs-thatch` ("Laid logs and thatch"):** Horizontal stacked log cabin walls between vertical corner posts, topped with golden straw thatch (`slantedroofing-thatch`), complementing sod-roofed `laid-logs` and plank-walled `log-thatch`.
2. **`log-sod` ("Boards and sod"):** Nordic/highland timber plank walls (`planks-{wood}-ud`) between corner posts (`log-placed-{wood}-ud`) topped with living green sod roofing (`slantedroofing-sod`), with optional framed post bays (`frame: [3, 4]`).

## New Regional Village Styles

Expanding the main village palette from 8 to 10 architectural traditions:

3. **`plaster-terracotta` ("Plaster and terracotta"):** Sunlit Mediterranean/Iberian/Levantine architecture built with lime `plaster-plain`, `plaster-square`, and warm `daub` (`tan`, `yellow`, `orange`, `pink`, `ash`) over pale `limestone`/`sandstone` stonebrick bases under `redclay`, `orangeclay`, `tanclay`, and `fireclay` hipped tile roofs.
4. **`copper-ashlar` ("Ashlar and verdigris copper"):** Prosperous alpine and guild-town cities built from dark `basalt`/`granite`/`slate`/`andesite`/`phyllite` ashlar and dressed quoins crowned with patinated green `copper` roofs (plus `slate` and `blackclay` variants) and sleek windowed hardwood doors.

## Live-Builder (`Handwork.Can`) Survival Cottages

Every module in Batch 22 uses strictly `Handwork.Can` roles (`wall`, `window`, `door`, `bed`, `firepit`, `stonefloor`, `woodfloor`, `roof`, `hip`) so `Architect.cs` can actively select and grow them in live survival villages across all 6 `"land": true` styles as well as all 10 regional styles:

- `empty/empty-u-nook` — Cruciform 4-door cross-gabled bare room (`empty 33`)
- `living/peat-crofters-hut` — Compact 7×7 hip-roofed central-hearth croft (`4 doors`)
- `living/twin-gable-cottage` — Cross-winged 9×9 two-bed hearth cottage (`4 doors`)
- `bedroom/double-alcove-bedroom` — Compact 5×7 two-bed chamber (`any` storey, `3 doors`, side-by-side double bed)

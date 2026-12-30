# Iron & Axle Industrial Halls: Sawmills, Stamp Mills, Millwrights & Freight Depots

## Vernacular & Mod-Ecosystem Fit

Batch 07 builds out the mechanized timber, ore-processing, and wagon-haulage district aligned with the planned **Iron & Axle** direction using 100% vanilla Vintage Story block roles (`shared.json`):

1. **`workshop/sawmill-shed`** (`9×9×4`, `sides open`): An open-sided timber-framed sawing shed where full logs (`T`) feed a long central carriage bench (`ttt`) and sawn boards (`'`) dry along the opposite bay, leaving three sides open for dragging long beams.
2. **`workshop/stamp-mill`** (`7×11×5`, `edge stone`): A stone-walled mechanized crushing and smithing hall pairing a charcoal forge (`FG`, `▪`, `A`, `m`) at the north end with **twin mechanical crushing stones (`Q`) driven by vertical spindles (`│`) and an overhead bevel-gear/axle shaft (`╬ ═ Φ`)** under heavy overhead log tie beams (`T@y4`).
3. **`workshop/millwright-hall`** (`9×11×5`, `underfoot stone`): A tall clerestory craft hall for shaping wooden gears, shafts, wheels, and carriages, lit by three tiers of flank windows and twin overhead chandeliers (`@@y3`), with drive-through wide cart doors at both ends.
4. **`storage/freight-depot`** (`9×11×4`, `edge stone`): A stone-walled wagon logistics depot with opposite wide gates (`wide north` / `wide south`), separated crate/barrel/vessel bays, clerestory windows, and a central weigh-in clerk's desk.

## Compatibility Notes

- All mechanical blocks in `stamp-mill` form a closed `Mills.cs`-valid transmission (`Q -> │ -> ╬ -> ═ -> Φ -> │ -> Q`) with zero open shaft ends.
- Joining `stamp-mill` (`7` wide) into the side of `millwright-hall` (`9` wide) and `freight-depot` (`9` wide) end-to-end onto `millwright-hall` (`9` wide) keeps roof widths strictly descending or aligned with zero gutters.

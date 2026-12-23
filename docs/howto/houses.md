# Letting a builder put up a house

A builder builds after a plan, block by block, on foot and with real materials. The plans are drawn by hand, so
what stands in the end is always a proper house. The first plan is a small house with a bed, a chest and two windows.

1. Spawn Thea the builder, found a village and agree on a bed and on work as `builder`.
2. Look at the ground where the door should be and enter `/villagepact house`. The door will face you. An outline
   shows the house for two minutes. If something is in the way, the ground is not level or the place belongs to
   somebody else, the answer says where. Nothing is dug away or filled in. The builder also has to get around the
   house, so a place right at a drop, a bank or a ditch of two blocks is refused.
3. Look at the chest with the materials and enter `/villagepact supply`.
4. Stand near the builder and enter `/villagepact build`.

The builder takes as much as fits into their pack, builds from the ground up, brings back what is left and goes on
until the house stands. If something is missing they finish what they can, say what they need, and go on when it lies
in the chest. They stop in the evening and go on the next morning, also after the game was closed. When their
agreement ends, the house waits for the next one.

You may help and put in parts yourself. A builder who does not get any further brings the materials back, tells you
why, and tries again after five minutes. If you do not want the house any more, stand near it and enter
`/villagepact house cancel`. What stands already stays.

| Part | What it can be made of |
| --- | --- |
| Walls | cobblestone, stone bricks, dry stone, mud bricks, packed dirt, planks, logs |
| Windows | glass blocks, or a wall block when there is no glass |
| Roof | any sloped roof block, and ridge blocks of the same kind |
| Door | a solid door |
| Furniture | a bed and a chest |

Everything in a wall is of one kind. The builder takes the kind of which there is most, and the house keeps it.

## Drawing another plan

A plan is a JSON file in `assets/villagersample/config/villagerplans`. `levels` are the floors from the bottom to
the top, each with one line of signs per row from north to south. `signs` says what each sign means: a part from the
table, and the side it faces. A dot is empty, and `"` is the other half of a bed or a door. The offline test `places`
builds every plan in all four directions and says which piece nobody could reach.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/house.py run/local-01/engine
```

The trial builds the small house, closes the game in the middle of it, and leaves out the door at first. Then it gives
up a second house while the builder works on it.

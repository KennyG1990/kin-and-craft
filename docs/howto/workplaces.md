# How villagers find their workplace

Give a hired villager an order and nothing else, for example `/villagepact cook <entity-id>`. They look
through the village, pick the nearest workplace where nothing is missing, and remember it until the order
ends. The goods may lie in any slot of the chest. Each one must be a single stack.

| Order | Works at | Supply chest | Free slots in the store |
| --- | --- | --- | --- |
| `hammer` | Anvil, with a firepit, an ingot mold and a forge | 1 firewood, 10 charcoal, 20 native copper nuggets, firestarter, tongs, fired crucible. The tool chest holds a copper hammer and 1 stick. Both may be the same chest | 1 |
| `timber` | A grown tree up to 48 blocks from the chests | Copper felling axe that lasts for the whole trunk | 3, or 4 for more than 16 logs |
| `potter` | A pit of one block with a stone surround and a roof, and clear floor to work on | 1 blue clay, 10 dry grass, 8 sticks, 4 firewood, firestarter | 1 |
| `glass` | Bloomery with a chimney | 4 quartz, 1 charcoal, firestarter, copper pickaxe, and room for 12 firebricks | 1 |
| `cook` | Firepit | Fired clay pot, empty fired bowl, 4 spelt grain, 3 firewood, firestarter | 2 |
| `baker` | Clay oven | 1 spelt flour, 4 firewood, firestarter, bucket with a litre of water ([or a reserve](bakery.md)) | 1 |

Everything except a tree must be within 12 blocks on the same floor. The store is a different chest. One
that holds nothing, or only earlier products of the trade, comes first. Villagers see about 27 blocks of
open ground around them, and do not see a way over steps yet
([#156](https://github.com/KennyG1990/vs-villagers/issues/156)).

A villager passes over anything that is locked, open, burning, not empty, out of reach on foot, or part of
another villager's running order. If no workplace is complete, the order is refused. The answer says what
is missing and where, for the two nearest places. Nothing is moved and the previous order stays as it was.

## Choosing a place yourself

Look at a chest and enter `/villagepact supply` or `/villagepact store` before the order. For the station,
look at it while you give the order. For a pit, look at its floor and enter `/villagepact kiln` first.
What you chose is used or the order is refused. The villager never takes another one in its place. They still
find whatever you did not choose. A choice counts for one order. `/villagepact clear` takes it back.

## Trying it in the game

`tests/live/trades.py` hires one villager in an empty test world, gives a single order without choosing
anything, checks the delivery, and then checks that the next order is refused with what has run out.

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/trades.py run/local-01/engine cook
```

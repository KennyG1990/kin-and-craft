# Where villagers work

Every villager with one of these trades has their own workplace, like their bed: one station and its
chests, saved with the village. They work there and nowhere else. If something is missing there, they say
what and where. They never go to another workplace instead, however close it is, and nobody else gets theirs.

They get it when you hire them. That is the nearest complete workplace that nobody has, or else the nearest
free station, which you can then fill up. A smith also gets the forge, the mold and the firepit within
6 blocks of the anvil at once. If there is no free station, they say so and get one with their first order.
A wood cutter's workplace is a tool chest and a store. The trees change.

Give the order and nothing else, for example `/villagepact cook <entity-id>`. The goods may lie in any slot
of the chest. Each one must be a single stack.

| Order | Works at | Supply chest | Free slots in the store |
| --- | --- | --- | --- |
| `hammer` | Anvil, with a firepit, an ingot mold and a forge | 1 firewood, 10 charcoal, 20 native copper nuggets, firestarter, tongs, fired crucible. The tool chest holds a copper hammer and 1 stick. Both may be the same chest | 1 |
| `timber` | A grown tree up to 48 blocks from the chests | Copper felling axe that lasts for the whole trunk | 3, or 4 for more than 16 logs |
| `potter` | A pit of one block with a stone surround and a roof, and clear floor to work on | 1 blue clay, 10 dry grass, 8 sticks, 4 firewood, firestarter | 1 |
| `glass` | Bloomery with a chimney | 4 quartz, 1 charcoal, firestarter, copper pickaxe, and room for 12 firebricks | 1 |
| `cook` | Firepit | Fired clay pot, empty fired bowl, 4 spelt grain, 3 firewood, firestarter | 2 |
| `baker` | Clay oven | 1 spelt flour, 4 firewood, firestarter, bucket with a litre of water ([or a reserve](bakery.md)) | 1 |

Everything except a tree must be within 12 blocks, and at most 3 higher or lower. Chests on another floor of a house do
not count. The store is a different chest. One
that holds nothing, or only earlier products of the trade, comes first. One that stands closer to someone
else's station is left alone.

Villagers find every place in their village that they can walk to. The village reaches 48 blocks from its
centre. They go up and down stairs, slabs and single blocks, and through doors that you may use. They need
two free blocks of height, and one more where they step up. They do not climb ladders or two blocks at once,
and do not walk over fences, furniture, beds or water. Tall grass and flowers are never in their way.
The potter pulls out what grows or lies in the pit and around it before lighting a fire.

Rain and snow put out a firepit and a forge under the open sky. The cook and the smith therefore look at the sky first, and
wait for dry weather that lasts long enough. When the rain comes anyway, they light the fire again after it and go on with
what is in it. Under a roof they work in any weather. Snow on the ground is in nobody's way.

An order is refused while something there is locked, open, burning, not empty, out of reach on foot, or
part of another villager's running order. Nothing is moved and the previous order stays as it was.

## Changing it yourself

| Enter | To |
| --- | --- |
| `/villagepact workplace` | See who works where, and with which chests |
| `/villagepact workplace <entity-id>` while you look at a free station | Move that villager there. For a pit, first look at its floor and enter `/villagepact kiln`. For a wood cutter, first look at the tool chest and enter `/villagepact supply` |
| The same while you look at their own station | Let them look again for everything around it |
| `/villagepact workplace free` while you look at a workplace, or at the ground where the station was | Take it away from whoever has it |
| `/villagepact workplace free <entity-id>` | Take away the workplace of that villager |
| `/villagepact supply` or `/villagepact store` while you look at a chest, and then the order | Give the villager another chest from then on |
| `/villagepact clear` | Forget the chests and the pit that you selected |

A new station comes with new chests, because the old ones may be too far away. A selection is for the first
villager you give an order. It waits for them if that order is refused. Two villagers can share a chest if
you select it for both. A station has only one owner. Nobody can be moved while they are working.

If a station is taken away, its villager tells you once and waits. Put it back in the same place or give
them another. If only a chest, or the smith's forge, mold or firepit is gone, they use another one beside
their station from the next order on, and tell you then. A wood cutter has no station, so select their new chest. A glassmaker breaks
the bloomery in every order and builds the next one in the same place. Keep that place free.

A workplace becomes free when you end the agreement or when the villager dies. It stays theirs when an
agreement runs out, so they can come back to it.

The miller, gardener, weaver and carpenter do not have a workplace of their own yet. They use what you
select for each order.

## Trying it in the game

`tests/live/trades.py` hires one villager in an empty test world, gives a single order without choosing
anything, checks the delivery, and then checks that the next order is refused with what has run out.
`tests/live/smith.py` has two smiths and two workshops, and checks that neither uses the other's.
`tests/live/village.py` puts seven villagers with six trades to work in one village at the same time.
`tests/live/walk.py` lets a wood cutter live 80 blocks from work, with stairs, a slab and a door on the way.

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/trades.py run/local-01/engine cook
```

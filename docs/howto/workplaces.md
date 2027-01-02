# Where villagers work

Every villager with one of these trades has their own workplace, like their bed: one station and its
chests, saved with the village. They work there and nowhere else. If something is missing there, they say
what and where. They never go to another workplace instead, however close it is, and nobody else gets theirs.

They get it when you hire them. That is the nearest complete workplace that nobody has, or else the nearest
free station, which you can then fill up. A smith also gets the forge, the mold and the firepit within
6 blocks of the anvil at once. If there is no free station, they say so and get one with their first order.
A wood cutter's workplace is a tool chest and a store. The trees change. In a camp with a [smith](smithy.md) or a [glassmaker](glassworks.md) they also [burn charcoal](charcoal.md).
A [butcher](animals.md#a-butcher) needs only a chest with a knife in it and four free slots, near a pen of the animal breeder.

Ask for something and nothing else, for example "Could you cook something?" The goods may lie in any slot
of the chest. Each one must be a single stack.

| Order | Works at | Supply chest | Free slots in the store |
| --- | --- | --- | --- |
| Copper hammer | Anvil, with a firepit, an ingot mold and a forge | 1 firewood, 10 charcoal, 20 native copper nuggets, firestarter, tongs, fired crucible. The tool chest holds a copper hammer and 1 stick. Both may be the same chest | 1 |
| Logs | A grown tree anywhere in the village | Felling axe of copper, or an axe of flint. When it does not last for the whole trunk, they do the rest with the next one | 3, or 4 for more than 16 logs |
| Fired bowls | A pit of one block with a stone surround and a roof, and clear floor to work on | 1 blue clay, 10 dry grass, 8 sticks, 4 firewood, firestarter | 1 |
| Glass | Bloomery with a chimney | 4 quartz, 1 charcoal, firestarter, copper pickaxe, and room for 12 firebricks | 1 |
| A meal | Firepit | Fired clay pot, empty fired bowl, 4 spelt grain, 3 firewood, firestarter | 2 |
| Bread | Clay oven | 1 spelt flour, 4 firewood, firestarter, bucket with a litre of water ([or a reserve](bakery.md)) | 1 |

Everything except a tree must be within 12 blocks, and at most 3 higher or lower. Chests on another floor of a house do
not count. The store is a different chest. One
that holds nothing, or only earlier products of the trade, comes first. One that stands closer to someone
else's station is left alone.

Villagers find every place in their village that they can walk to. The village reaches to the border of its
[land](land.md). They go up and down stairs, slabs and single blocks, and through doors that you may use. They need
two free blocks of height, and one more where they step up. They do not climb ladders or two blocks at once,
and do not walk over fences, furniture, beds or water. Tall grass and flowers are never in their way.
The potter pulls out what grows or lies in the pit and around it before lighting a fire.

Rain and snow put out a firepit and a forge under the open sky. The cook and the smith therefore look at the sky first, and
wait for dry weather that lasts long enough. When the rain comes anyway, they light the fire again after it and go on with
what is in it. Under a roof they work in any weather. Snow on the ground is in nobody's way.

An order is refused while something there is locked, open, burning, not empty, out of reach on foot, or
part of another villager's running order. Nothing is moved and the previous order stays as it was.

## Changing it yourself

Ask them: "Could you work somewhere else?" They look at every other station of their trade in the village and take the best one that
nobody has. Ask again, and they take none of those that they have had. When there is no other, they say so. Ask when they have finished
what they are doing. An animal breeder stays with the herd.

To say where somebody is to work, open the [village window](rooms.md) and say what a room is for: whoever has that trade looks there
first. In a room that nobody may use, nobody works.

A new station comes with new chests, because the old ones may be too far away. A station has only one owner.

If a station is taken away, its villager tells you once and waits. Put it back in the same place or give
them another. If only a chest, or the smith's forge, mold or firepit is gone, they use another one beside
their station from the next order on, and tell you then. A wood cutter whose tool chest is gone
looks for another one when you ask them to work somewhere else. A glassmaker breaks
the bloomery in every order and builds the next one in the same place. Keep that place free.

A workplace becomes free when you end the agreement or when the villager dies. It stays theirs when an
agreement runs out, so they can come back to it.

A [farmer](farming.md) works at the beds that you have dug, with one chest for seeds and harvest.

The miller, gardener, weaver and carpenter do not have a workplace of their own yet, and do not work by themselves.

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

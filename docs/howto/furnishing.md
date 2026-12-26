# Letting a villager set up a workplace

Give a villager an empty room and the things for their trade, and they make it their workplace. You do not say what
goes where. They walk in, look around, work out where everything fits, and put it there.

1. Build a room with walls, a roof and a door, up to 14 blocks on each side. Leave it empty: a table or a shelf on the
   wall means that you use it. Pillars, carpets and lamps are fine.
2. Put the furniture into one chest in the village, outside the room or in it. Add tools and materials if you like.
3. Hire the villager for good. They look for a room by themselves when they have no workplace, once a minute.

| Trade | Room | What they need |
| --- | --- | --- |
| Smith | smithy | 3 chests, forge, anvil, ingot mold, 4 firewood and 1 dry grass for the firepit |
| Cook | kitchen | 2 chests, 4 firewood and 1 dry grass for the firepit |
| Baker | bakery | 2 chests, clay oven |
| Glassmaker | glassworks | 2 chests, bloomery with chimney |
| Wood cutter | wood store | 2 chests |

A potter needs a pit in the ground, so they do not work in such a room yet.

They take the smallest room that is big enough, and one with several doors only if there is no other. If the furniture
does not fit, they say so, look at the next one, and try this one again after five minutes. To keep a room for something
else, open the [village window](rooms.md), click the room, and say what it is for or that nobody may use it.

What they decide always leaves a way to everything: they can walk up to each thing, a chest opens into the room, and
nobody gets shut in. Afterwards they carry over the tools and materials that are still in the first chest.

Whoever carries tools of their own puts them into the first chest for that time, so it needs some free slots. One chest is
for one villager at a time.

If the game was closed in between, they go on with what they had decided. If something is missing or the chest is gone,
they look for another chest with it, and otherwise say what they need. You may help and put it down yourself. A workplace
that somebody made for them comes first: then they do not look for a room. When they leave or die, the room is free.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/furnish.py run/local-01/engine smith
```

The smith first finds a table in the room, and sets everything up a second time at the end. The trial also plays with `cook`, `baker` and `glass`. The game is closed and opened again while they set things up.
The offline test `furnish` lets them furnish rooms of many shapes, and checks every one on foot.

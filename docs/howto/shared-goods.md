# Goods that go from one villager to another

Everybody works from their own supply chest and delivers into their own store chest. When something is missing for the next
order, they look into the stores of the others in the village and fetch it themselves.

| Made by | Goods | Used by |
| --- | --- | --- |
| Wood cutter | firewood, sticks | Smith, potter, cook, baker |
| Potter | fired bowls | Cook |
| Smith | hammers | The smith, when the old one is worn |

Everything else, such as clay, grain and copper, still has to be brought by you.

## What they do

- They take enough for up to four orders, as much as there is, and as much as they can carry. One tool is enough.
- They go only to store chests of villagers who work in the same village. They never touch your other chests, or a chest
  that somebody works from. A store that is also the supply chest of somebody else is only for the two of them.
- What somebody is already on their way for is left for them. If a neighbour lacks the same, they leave enough for one
  order, as long as there is enough for both.
- If you were faster, they turn back and say so.
- If you close the game on the way, they go on afterwards with what they carry.

A villager without a complete supply chest takes the one that already holds more than half of what they need, and says so.
So put in what only you can bring, and the rest comes by itself.

## When nobody has it

The one who makes it starts, even if the village has enough. They make at most four times as much as the village keeps.
Somebody whose number is 0 does not. See [how much the village keeps](own-work.md#how-much-the-village-keeps).

If firewood is missing, the wood cutter takes up to eight logs from their store, splits them beside the tool chest and
stores the firewood, as much as there is room for. One log gives four pieces and wears the axe once, as it does for you.
Without logs they fell a tree first. If the store is full or the axe is worn, they tell you.

## When you ask

`/villagepact baker` also works while the firewood is missing. The baker tells you what they get first, and from whom, and
bakes after that. If there is none yet, they tell you who makes it, and wait. Asking again while they wait is still one
order. They only wait for somebody who stays for good and makes it without being told. If something is missing that nobody
here makes, such as water, they say what it is and take no order.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/share.py run/local-01/engine
```

A wood cutter, a baker, a potter and a glassmaker begin without firewood, and with quartz for one order. At the end every
log, stick and piece of firewood is counted.

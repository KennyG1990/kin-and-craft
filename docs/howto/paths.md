# Paths between the houses

As soon as a village has two buildings, it plans paths between their [front doors](rooms.md). A new house joins the nearest
path that is already there, and not the middle of the village. Where the way around would be long, a second path is added.

The same guide is in the handbook of the game: *Villages: Paths between the houses*.

## How they come to be

At first nobody lays them. The village counts how often villagers step on each block of a planned path:

| Steps | What is left of the grass |
| --- | --- |
| 3 | sparse |
| 7 | very sparse |
| 12 | none |
| 20 | trampled earth |

Tall grass on a path goes away with the second step. Everywhere else the ground stays as it is.

Trampled earth makes nobody faster. Stone and wood do. When you lay a path of these, the village makes it part of its own
paths, and leaves your blocks as they are.

## Stones on the ones they use most

In a camp, somebody who has nothing else to do lays stones where people walk most: on bare earth that they have stepped on forty times, and from there on along the path. It
begins at a door and goes on from there, so it becomes one piece. For each block they take four stones of one kind and one block of soil
out of the chests, as in the recipe of the game, and bring the trampled earth back. Sixteen stones always stay for something else.

## Stairs where it goes up or down

Where a path goes up by one block, they lay a stair of the same stone (#629). It costs as much as a flat piece. It lies in the upper
block, with its low side to the lower one, so it faces the way the path runs and never to the side. Where two ways come up to the same
block, it faces the one that more people take.

Stairs come first. Nobody waits until such a place is as worn as the others, and a flat piece that lies there already is taken out for a
stair. When nobody comes up there any more, for example because a house was built below, a flat piece takes its place. A stair that you
laid stays the way you laid it.

They do the same in a village of your own. A stone that you laid stays the way you laid it.

## Where they go

- Around houses, yards, trees and water, and around places where a house is going to be built.
- Rather a little longer than up and down.
- At most 46 blocks from the middle of the village. A door that no path can reach is left out.
- The ground only changes where the owner of the village may build.

## What villagers do with them

They keep to a path when it is not much longer than the straight way. A house that they [think of
themselves](houses.md) stands beside a path, with its front door to it. They open the gate of a fence and close it
behind them. Nobody gets through a gate with a padlock.

Gravel and bridges are not there yet.

## Trying it

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/paths.py run/local-01/engine
```

The trial puts up a hamlet on a lawn, waits for the paths, watches a smith walk home, and lets the grass wear off. Without the
game, `dotnet run --project tests/modules -c Release -- Villagers/assets/kinandcraft/config/villagermodules --paths 24`
plans paths for 24 villages on flat and hilly ground, and checks that every door is joined and nothing is in the way.

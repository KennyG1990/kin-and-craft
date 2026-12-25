# When something dangerous comes

Villagers run from it. [Guards](guards.md) fight it.

## What they run from

Drifters, bowtorns, shivers, locusts, and grown wolves, bears and hyenas, once one is within 12 blocks. They go by the
marks that the game gives its creatures, so creatures of other mods count when these have the same marks. Whatever is more
than 5 blocks under the ground is in a cave, and nobody minds it. Animals that are used to people, from the second
generation on, do not count. Whoever is hurt runs too, also from a player.

Something that has stayed in one place for a minute is penned in, in a pit or behind a wall. People then go on with their
work and only keep 4 blocks away from it, until it moves again.

Whatever attacks players goes after villagers too. In a world whose own setting for hostile creatures is passive or off,
nothing does.

## What they do

| Where they are | What they do |
| --- | --- |
| Outside | They run into the closest closed room, unless the way there leads past the danger. Without one they run over open ground, but not out of the village |
| In a closed room | They go on with what they do in there, and do not go out |
| In bed | They stay there until they are hurt |
| Without any way out | They hit back, with the tool in their hand or with their fists |

A room is closed when the game counts it as one: walls, a roof and doors, without a gap. A lean-to does not help. The game
does not look whether a door stands open, so something can walk in. Then they leave that room and look for another one.

When nothing has been near for about 6 seconds they go back, and finish what they had begun. As long as it still is within
12 blocks of the place where they ran from they wait, but not longer than a minute and a half. They keep what they carry. A
pot that was on the fire is still on it.

For five minutes after that nobody goes to gather, fell a tree or dig within 20 blocks of what they ran from, wherever it
walks. Once it is dead or gone they do. A tree that you point at yourself is felled all the same.

The founder and the helpers read who runs from what, and where. They read it once, and again only after two quiet minutes.

## Before a storm

About an hour of game time before a temporal storm begins, everybody walks into a closed room: the one where they sleep, or
else the closest one. Whoever works in a closed room goes on with that. They wait inside until the storm is over, each in a
place of their own, and then finish what they had begun. Where no closed room is within reach they go on with their work.

Nobody begins to melt or to forge copper or lights the oven when a storm is close, and a smith does not leave hot copper
for a storm that is still an hour away. When they have to leave after all, bread burns and copper goes cold. What happens
then is in [Interrupted orders](interrupted-orders.md).

## When somebody cannot get out

Somebody who falls into a pit or a pond, or stands on a wall, notices it after about half a minute, and in water after 8
seconds. In a cave, or on a rock that is large enough to walk about, it takes up to a minute until they notice that no way leads
home. Then they climb: up or down along a wall, up to 64 blocks high and 56 to the side, or out of the water. Nothing is dug or
built for that. In the middle of a job they first end what they can.

Nobody walks about or visits somebody where they could not walk back from. A cave is no shelter for them, neither from the rain
nor from an animal, unless it is a room of the village.

Nobody climbs through a roof or a closed door. When they find no way out three times, the founder and the helpers read where
they are.

## When somebody dies

What they carried lies on the ground. The body stays for a day. The founder and the helpers read where it happened and who did
it. The bed and the workplace are free again.

## What does not work yet

- Whoever works at a mill, in a garden, at a loom or as a carpenter does not run while they work.

## Check it

```powershell
python -B tests/live/danger.py <folder with SocietySim.Cli.dll>
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> hunt
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> pen
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> baker
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> smith
python -B tests/live/storm.py <folder with SocietySim.Cli.dll>
python -B tests/live/storm.py <folder with SocietySim.Cli.dll> late
python -B tests/live/stuck.py <folder with SocietySim.Cli.dll>
```

Each starts a server on this computer. The first one sends a drifter and a wolf to a cook at work. In the second one a
drifter hunts the cook by itself. In the third one a drifter is shut in between them, and another one stands in the hut where
they hide. With `baker` and `smith` a wolf keeps them away until the bread has burned, or the copper on the anvil is cold.
The next two bring a storm to four villagers at work, once so late that the smith has to leave the copper. The last one puts
a cook into two pits, into a pond and on top of a pillar.

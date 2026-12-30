# When something dangerous comes

Villagers run from it. [Guards](guards.md) fight it.

## What they run from

Drifters, bowtorns, shivers, locusts, and grown wolves, bears and hyenas, once one is within 12 blocks. Whoever is hit from farther away, such as by a
bowtorn, runs until it does not reach them any more.
Bears, wolves and hyenas are faster than they are. Where no closed room is close by they run from those before they are
seen: 4 blocks farther away than the animal hunts from. That is 20 blocks for a bear and 19 for a wolf, and more in hard frost.
While a wolf sleeps, 12 blocks are enough: only a player, a blow or shouting wakes it. It can also wake up by itself, and then they run from farther away. A bear gets up for anybody. They go by the
marks that the game gives its creatures, so creatures of other mods count when these have the same marks. Whatever is more
than 5 blocks under the ground is in a cave, and nobody minds it. Animals that are used to people, from the second
generation on, do not count. Whoever is hurt runs too, also from a player.

Something that has stayed in one place for a minute, and cannot walk away from there, is penned in, in a pit or behind a
wall. A bear that sleeps in the open is not. When it is penned in, people go on with their
work and only keep 4 blocks away from it, until it moves again.

A bowtorn also shoots over a fence. Once it has hit somebody, all of them stay out of its reach, whether it is penned in or not, and go nowhere on a way that leads closer to it. That ends five minutes after the
last time that it hit somebody or took aim at them. In a closed room nobody has to run from it.

Whatever attacks players goes after villagers too. In a world whose own setting for hostile creatures is passive or off,
nothing does.

## What they do

| Where they are | What they do |
| --- | --- |
| Outside | They run into the closest closed room, unless the way there leads past the danger, or the danger stands at the door. Without one, or when something fast can cut them off on the way there, they run over open ground, straight and not along the paths. They leave the village only while something fast is after them, and come home when it has given up. When the danger gets there before them, they turn round and run somewhere else. With a bear or a wolf after them they go on when only 8 steps are left, because both are faster than they are. Nobody does that while it sleeps or goes for somebody else |
| In a closed room | They go on with what they do in there, and do not go out |
| In bed | They stay there until they are hurt |
| Without any way out | They hit back, with the tool in their hand or with their fists |

A room is closed when the game counts it as one: walls, a roof and doors, without a gap. A lean-to does not help. The game
does not look whether a door stands open, so something can walk in. Then they leave that room and look for another one.

When nothing has been near for about 6 seconds they go back, and finish what they had begun. As long as it still is within
12 blocks of the place where they ran from they wait, but not longer than a minute and a half. They keep what they carry. A
pot that was on the fire is still on it.

For five minutes after that nobody goes to gather, fell a tree or dig near what they ran from, wherever it
walks. Once it is dead or gone they do. A tree that you point at yourself is felled all the same.
Nor does anybody set out for a place where they would have to turn round at once, because something is about there: within
20 blocks of it, and 28 for a bear where no closed room is close by.

A wolf, bear or hyena that stays where they work is driven away. When it has kept them from their work for 20 seconds, everybody
who looks out for it from a distance shouts at it, and it runs. When it goes for somebody, or comes back within a minute, they shout at once. Two people are enough for a wolf, and three for a bear. When only one of them is near it, the closest others stop their work and come to help. Whoever is far from the others runs to them, because out in the open nobody gets away from a wolf. A pack is driven off like that too, one after the other. When it goes for somebody at night, those who sleep in the open close by get up and help. While a guard fights it nobody shouts. Whoever is alone and stands out of its reach goes back to work after a while. In
a closed room they first wait for a minute and a half and longer. Nobody goes near it for that. 

Drifters, bowtorns and their like do not mind a noise. When one of them has kept people inside for a minute and a half, by day, and no
guard goes for it, those who are strong enough together take what they have and go for it: two for a weak one, up to four for a
stronger one. They come back together too, also when they cannot get to it. After that they wait for three minutes before they try
again, and longer each time. Whoever is badly hurt turns back. They leave one alone that has more than 20 health, also when several stand close
together. Then they stay inside until you or a guard takes care of it, or until it is gone.

Everybody runs for their life at the same speed, also those who walk slowly otherwise. Only the quick ones are faster.

The founder and everybody with a rank read who runs from what, and where. They read it once, and again only after two quiet minutes.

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

Nobody climbs through a roof or a closed door. When they find no way out three times, the founder and everybody with a rank read where
they are.

## When somebody dies

What they carried lies on the ground. The body stays for a day. The founder and everybody with a rank read where it happened and who did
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
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> far
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> door
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> lone
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> past
python -B tests/live/danger.py <folder with SocietySim.Cli.dll> nap
python -B tests/live/wolf.py <folder with SocietySim.Cli.dll>
python -B tests/live/wolf.py <folder with SocietySim.Cli.dll> pack
python -B tests/live/wolf.py <folder with SocietySim.Cli.dll> asleep
python -B tests/live/storm.py <folder with SocietySim.Cli.dll>
python -B tests/live/storm.py <folder with SocietySim.Cli.dll> late
python -B tests/live/stuck.py <folder with SocietySim.Cli.dll>
```

Each starts a server on this computer. The first one sends a drifter and a wolf to a cook at work. In the second one a
drifter hunts the cook by itself. In the third one a drifter is shut in between them, and another one stands in the hut where
they hide. With `baker` and `smith` a wolf keeps them away until the bread has burned, or the copper on the anvil is cold.
With `far` a bear comes from a distance, and with `door` something stands in front of the only door. With `lone` a wolf goes for
somebody who is alone and slow, from every side, in January. With `past` it is at their heels. With `nap` a wolf sleeps beside the only door, and with `nap bear` a bear, which gets up.
In the next one a wolf comes between the chests of a camp ten times, and in the one after that two at once. The next two bring a storm to four villagers at work, once so late that the smith has to leave the copper. The last one puts
a cook into two pits, into a pond and on top of a pillar.

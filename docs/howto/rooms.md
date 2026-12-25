# How a village knows its buildings

The village finds its rooms by itself. What stands in a room decides what the room is: an anvil, a fire and a chest make
a smithy. Rooms that are joined by doors, open doorways, stairs or ladders are one building. When you build or
break something, the village looks again a few seconds later.

You can give every building and every room a name, say what a room is for, or keep everybody out of it. What you say
always wins over what the room looks like.

The same guide is in the handbook of the game, which opens with **H**: *Villages: Buildings and rooms*, and *Villages: What
every room needs*. The **Guide** button in the village window leads there.

## The window

Press **K** for the village and choose **Buildings**.

- On the left are all buildings, the ones that you named first.
- In the middle is the floor plan, with north at the top. Every kind of room has its colour, and signs show beds,
  chests, fires and so on. **Up** and **Down** show the other floors. Red circles are holes in a wall or roof.
- On the right is what you chose. Click a room to name it, to say what it is for, or to keep everybody out. Click it again
  for the whole building. You also see who sleeps and works there, which beds are free, and what is missing.
- The yellow arrow points to the **front door**. The village takes the door that guests would take, into the living room or
  the workshop, and not the one of a bedroom, a store or a garden. When a building has several doors that lead out, you can
  choose another one. New houses are put beside a path when there is one, with their front door to it.

**Show me** colours the floors of that building in the world, with the names over them. **Shift + K** does it for the
whole village, and takes the colours away again. They fade after two minutes.

## What villagers do with it

- They do not work in a room that nobody may use. They take nothing out of its chests and bring nothing there. That also
  counts while you rebuild the room. What somebody has begun, they finish first.
- They look for work in a room that is meant for their trade first. If you say that an empty room is a smithy, a
  smith who [sets up a workplace](furnishing.md) takes that one, and nobody else does.
- Whoever moves in after a talk takes a free bed in a closed room first, and never one in a room that nobody may use.
- They use your names when they say where they work.

## What makes a room

A closed room has walls, a roof and a way in. An open door is no hole. Things
like carpets, lamps and pictures never change what a room is, except that a great hall needs some. A room can be several
things at once: the first one is its main use, and the others are shown as "also".

The complete list with all needs is one file:
[villagerrooms.json](../../Villagers/assets/villagersample/config/villagerrooms.json). The first line that fits is the
main use. `least` is what a room needs and `most` is what it may have.
The page in the handbook is made from this file.

| Group | Rooms |
| --- | --- |
| Living | one-room home, private, couple's, shared and children's bedroom, bunkhouse, living room, hallway, empty room |
| Food | kitchen, bakery, dining room, tavern, great hall, dairy, press house, distillery |
| Work | smithy, casting room, glassworks, pottery, mill, carpenter's shop, wood store, builder's yard |
| Storage | storeroom, cellar, barrel room, armoury |
| Community | library, school, chapel, shop, guardroom |
| Farm | greenhouse, stable, animal pen, henhouse, bee yard, garden |

Infirmary, weaver's room and guest room have nothing that shows what they are, so only you can say it.

## Names while you build

A room keeps its name when it grows, or when you put a wall through it: the larger part keeps it. When two rooms become
one, a named room wins. If a building or a room is gone, its name waits for one day of the game, in case you build it again.

## Commands

Everything also works without the window. Stand in the room.

| Command | What it does |
| --- | --- |
| `/villagepact map` | All buildings with their rooms and holes |
| `/villagepact room` | The room that you stand in |
| `/villagepact room name Ada's kitchen` | Gives it a name. Without a name it takes the name away |
| `/villagepact room use smithy` | Says what it is for. Without a room it is what it looks like |
| `/villagepact room keep` and `free` | Nobody may use it, or everybody may again |
| `/villagepact building name Old mill` | Gives the whole building a name |
| `/villagepact building front` | Makes the door beside you the front door. With `auto` the village chooses again |

## Limits

- The village sees 48 blocks in every direction and 24 up and down from its middle, and only while its owner is there.
- Nobody builds what is missing in a room yet.
- Villagers open fence gates and close them behind them. What you leave open stays open, except for the gate of a pen with a trough. A gate with a padlock is a wall to them, as a locked door is.

## Checks

`dotnet run --project tests/modules -- --rooms` checks the room list against the blocks of the game, finds the rooms of
480 buildings from the [module library](modules.md), makes 576 holes in them, and builds and tears down around named
rooms. `python -B tests/live/rooms.py <simulation>` puts a hamlet into the game and compares what the village sees there.

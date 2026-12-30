# Your first evening with a village

From an empty server to a builder at work on their first house. Try it on a copy of your world. The handbook of the game has
the short version: *Villages: The first evening*.

## Before you begin

[Put the mod on the server](server.md#put-it-on) and give the same file to every player. You need to be an admin of the
server to found a village, or set `Founders` to `everyone`.

## 1. Found the village

Go to open ground that is not steep, with trees not far away. It does not have to be level. Land that you have claimed is fine, and so is a claim where you may build.
Stand where the middle of the village should be, press **K**, choose **Village**, and then *Begin a village here*. The name can have
several words, up to 30 letters, and you can change it later. Without a name the village gets one that suits the land, such as Heronford or Upper Oakshaw. Its land is
36 plots of 16 by 16 blocks around that place. With more people it gets more, and you can buy more on its map.

It cannot be moved. The next village can begin anywhere else, with its middle at least 128 blocks away from this one.

## 2. Wait for the first visitor

About an hour later in the game, or two minutes at the usual speed of a server, somebody comes on foot. The chat says who
and from where: "Thea, a builder, comes to Dale from the west and looks for a home." They walk to the middle and look around.

Meanwhile, put down a bed. Any bed will do. Leave room to stand beside its head.

## 3. Hire them

Right click them and choose "Would you live here and work as a builder?" They think it over and name the bed they would take.
Choose "Agreed. Welcome!" They stay from now on.

Visitors go on after three days if nobody hires them. The next one comes about two hours after somebody was hired. When four
people live in the village, somebody comes about once a day. The trades that the village lacks come first: a builder, a wood
cutter, a cook, a [guard](guards.md), a potter, a smith, a baker, a glassmaker, a [farmer](farming.md), an [animal breeder](animals.md) and a [butcher](animals.md#a-butcher).

## 4. See what they do, or give them work

Whoever lives there begins by themselves. They gather, put up a chest for all of them, make a fireplace, and build a house as
soon as there is a builder. What you ask for comes first. With these things they get on faster:

| Who | What helps them |
| --- | --- |
| Builder | A saw for boards and doors, and a chest near the middle with whatever you want built in. Ask "Could you build a house?" and let them think of one. They say what is missing. |
| Wood cutter | A felling axe of copper, and a second chest for the logs. They fell the grown trees in the village. |
| Guard | Nothing. They bring their spear and walk [their round](guards.md) by themselves. |
| Animal breeder | A pen with a large trough, and a chest for hay outside. [More about animals](animals.md) |
| Farmer | Beds that you have dug, and a chest with seeds beside them. [More about farming](farming.md) |
| The others | [Their station and tools](workplaces.md), with most of what they need in the chest beside it |

They [find work themselves](own-work.md) from then on, and sleep in their bed at night. Everybody needs a bed of their own.

## 5. Let others help

On the same page you can pick a player who is there and *Let them help*: they can hire people and give work too. Everybody can
talk with villagers.

## Who comes, and how many

The page **Village** shows who waits to be hired, or why nobody comes and when somebody will. *Take nobody new* keeps everybody
away until you change it back. Only whoever has read a notice on your [hiring board](hiring-board.md) still comes.

You can also say whom you want, down to what they are like, with a [hiring board](hiring-board.md).

Somewhere there are [camps](camps.md) of people who live by themselves already. They do not come to be hired.

`Newcomers`, `MostVillagers` and `MostVillages` in [`ModConfig/villagers.json`](server.md#put-it-on) say the same for the whole server.

Nobody comes at night, while no player is within 128 blocks, or where there is no way on foot to the middle.

## When something is not right

- **Nobody comes.** The page **Village** says why, and when somebody will come.
- **A villager stands still.** Look at them: their name tag and window say what they wait for.
- **Something else.** `Logs/server-main.log` in the data folder of the server says what happened. Keep a copy of it.

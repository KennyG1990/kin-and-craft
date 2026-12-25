# Mines

The people of a [camp](camps.md) dig for ore and stones when there is nothing left to pick up around them. Nobody tells them to.

## What you see

Somebody takes the pickaxe out of the tool chest, and a hammer and two torches if there are any. They walk to a place outside
the village and dig a stairway into the ground: one block wide, three high, one step down for each step forward. So everybody
can walk down and up again, you too.

- **Where ore lay on the ground** there is more of it below, as in every world of the game. The stairway goes down nine steps
  under that place. They take the ore that they can see from it and reach with their arm.
  When a house stands in the way, they go in from further off.
- **Without ore** they look for a place with rock at most eight blocks below the grass, and go down until they are in it.
- At the end they go straight on for a while, for the stones.

They walk home after 36 blocks or when their hands are full, and go again. With a hammer they break the ore into nuggets on the
spot, as many as you would get. Earth stays where it falls. Every fifth step they hang up a torch. A torch burns for two days.
When a new one is needed and none is left in the tool chest, they make some of two dry grass and a stick each, before they go down.

A camp wants 128 nuggets and 256 stones. One of them digs at a time, and only whoever has nothing else to do.

## Where they do not dig

- Under a house, the ground that it keeps for more rooms, a path, or within 10 blocks of the fire.
- On land that somebody else has claimed.
- Next to water or lava, below sand and gravel, or on into a cave. There the mine ends, and they begin another one. A
  village has up to six.
- Through anything that their pickaxe is too soft for. With copper that is iron ore, for example.

An admin finds the places in the log of the server: "they begin a mine at", and later why it ends.

## What they cannot do yet

- They build nothing of the stones, and nobody in a camp melts the copper.
- In your own village nobody digs a mine by themselves.
- Camps from an older version of the mod have no pickaxe.
- The mine is not on the map of buildings.

## Check it

```powershell
dotnet run --project tests/Transport.csproj -- errands
python -B tests/live/mine.py <folder with SocietySim.Cli.dll>
```

The first one digs mines in made-up land and looks at every step whether they can walk home. The second one starts a server
with a world that the game generates, puts copper into the ground near a camp, and waits until nuggets and stones are in its chest.

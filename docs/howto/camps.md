# Camps: villages that begin by themselves

A world with this mod has a couple of small camps somewhere. Nobody founds them, and nobody tells the people there what to do.

## What you find

Two to five people around a fire. Each has a bed of hay, and there are three chests: one with an axe and bread, one with what
they brought along for their first house, and an empty one. One of them can build and one knows wood. The others have trades of
their own, so no two camps are alike. The camp has a name that
suits the land, such as Heronford by the water, and there is no house yet.

They want a roof first. The builder thinks of a house for all of them, finds a place for it and builds it with what they
brought along. When it stands, they move from the hay into its beds. Somebody new comes to
them when there is a free bed in a house.

You can talk to them. The camp belongs to nobody, so you cannot hire them away or give them work.

## What is safe from you

The ground around the fire, 10 blocks to each side, and every house of theirs from the moment the builder plans it. You can
walk through their doors. You cannot open their chests, sleep in their beds, or break or build anything there. The land around
that is free. The game does this as it does for land that a player has claimed, so an admin in creative mode can still
change everything. The server admin can set `CampsAreSafe` to `false`, and then the camps are open to everybody.

A village that you found is yours to protect, with `/land claim`.

## Where they are

The places are chosen when the mod first runs in a world: 300 to 1,000 blocks from where players begin, on level land with
water and trees near, not close to a village and not on claimed land. The people are there once a player comes within 160
blocks. Nobody announces them. An admin can enter `/villagepact camps` to see where they are.

In `ModConfig/villagers.json`, `Villages` says how many there are. The server admin can set it to `0`. Camps that are there
stay. Their people count for `MostVillagers`.

## What they cannot do yet

- They build with what they brought along. [They do not gather it themselves](https://github.com/KennyG1990/vs-villagers/issues/282).
- After the roof they have [no next goal](https://github.com/KennyG1990/vs-villagers/issues/279).
- They rest while nobody is near, as [every villager does](server.md#who-has-to-be-there).

## Check it

```powershell
python -B tests/live/camps.py <folder with SocietySim.Cli.dll>
python -B tests/live/camps.py <folder with SocietySim.Cli.dll> house
python -B tests/live/camps.py <folder with SocietySim.Cli.dll> none
python -B tests/live/camps.py <folder with SocietySim.Cli.dll> heir
```

It starts a server with a world that the game generates, and nobody gives an order. The second one stays until the first camp
has moved into its house. In the third one the admin wants no camps at first. In the last one the only builder dies, and the
next one goes on with the house.

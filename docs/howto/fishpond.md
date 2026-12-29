# A fishpond in the sea

A stone wall closes off a shallow bay, and a gate of slats lets the water in and out. The sea stocks the pond, the light feeds
it, and people catch the grown fish at the gate. The page "Villages: A fishpond" in the handbook of the game tells players how to
build one. This page is for whoever runs a server or changes the rules.

## What the server keeps

Everything about a pond is in its gate: the oldest gate when there are several. Fish are counted in shoals, not as animals. While a
player is within 48 blocks up to twelve of them swim in the pond, and they are gone again when nobody is there. Killing or catching one
takes it out of the count.

The gate looks at its water when a block nearby changes, and once a minute while it is loaded. It reads the land beside the game, so the
server does not wait for it. Water never moves: the tide is a number that says which way it runs, twice in and twice out a day.

When nobody was there for a long time the pond catches up, up to 90 days.

## Settings

In `ModConfig/villagers.json`, under `Fishponds`. They count from the next start of the server.

| Setting | Normal | What it does |
| --- | --- | --- |
| `Tide` | `true` | Without it a little water goes through all the time, and fish can be caught at any hour. |
| `Damage` | `true` | Whether storms crack the wall of a pond. Nothing else is ever damaged. |
| `Villages` | `true` | Whether communities that live by themselves build ponds of their own. |
| `Visible` | `12` | How many fish of one pond can be seen at once. |
| `Fry` | `1` | How many young fish come in. |
| `Growth` | `1` | How fast they grow. |
| `Algae` | `1` | How much food grows. |
| `Harvest` | `1` | How easily one is caught. |
| `Clogging` | `1` | How fast weed fills the gate. |

## Ponds of a village

A community that lives by itself thinks of a pond when at least four people live there, one of them a wood cutter, and nobody waits for a roof. It looks for a bay
within 46 blocks that a wall of at most three blocks of depth can close, with the stones that lie around there. It goes through the whole work in thought first, so
that nobody ends up in the water with no way out. When there is no such bay it looks again after some days. `server-main.log` says what they decided and why.

The builder mends holes later on. When food runs short, somebody makes a dip net out of sticks and rope and goes to the gate, one person at a time. They set out when the tide runs
or is less than an hour away, take five fish at most, and never the last four grown ones. Whoever is there also clears weed and ice away, and somebody goes for that alone when the
gate is blocked. The fish come home cleaned. The cook puts them into a stew when there is a pot, because a piece of fish feeds nearly four times as many that way, and roasts them otherwise.
Nobody eats raw fish. The wood cutter only goes when nobody else can, and the builder when there is no wood cutter either. Guards never leave their watch for it.

When they get no further with a hole, because there are no stones, the pond stays theirs, and they try again after a day.

In a village of a player nobody works at the pond yet.

## Other blocks and other fish

A wall can be of any solid block. What it lets through and how it holds depends on the material. A block of another mod
says so itself with `"attributes": { "pond": { "leak": 0.5, "hold": 1 } }`. Leak goes from 0 to 1, and one block of loose stone holds 1.

The kinds of fish are in `config/villagerpondfish.json`: the animal, the item that one gets, how many kilograms it can weigh, and
whether it hunts. Where each kind lives comes from the game's own file of that animal. Another mod can add kinds with a patch.

## Where the idea comes from

Fishponds of this kind, loko iʻa, are a Hawaiian achievement. Kuapā is the wall and mākāhā the gate. Good places to read about the real ones are the
Hawaiʻi Sea Grant program, the state's fishpond assessment of 2013 and Hakai Magazine. The tide without moving water, the deep place as a refuge and all the
numbers are made up for the game. Whoever works a real pond and finds a mistake here is right.

## Check it

`python -B tests/live/fishpond.py <engine folder>` closes off natural bays on a server of its own. `python -B tests/live/pondcrew.py <engine folder> <bays.json>` lets a
camp build a pond, mend it and live from it, with a restart in between. `python -B tests/live/pondview.py <engine folder> <folder>` takes pictures in the
stable editor. The rules themselves are in the group `pond` of the offline tests.

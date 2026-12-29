# A village on a server

Several players can use one village. This guide is for whoever runs the server or opens their world to others.

> There are only [release candidates](https://github.com/KennyG1990/kin-and-craft/releases) so far. Try one on a copy of your world first. See [what is proven and what is not](https://github.com/KennyG1990/kin-and-craft/issues/253).

## Put it on

There is one file for the server and for the players. The game starts the right part of it by itself.

| Where you play | Where the file goes | What it does there |
| --- | --- | --- |
| Alone, in your own game | `Mods` folder of your game | Everything: the villagers, the simulation and the windows |
| On a server | `Mods` folder of the server | The villagers, their villages and the simulation |
| Each player who joins the server | `Mods` folder of their game | Shows the villagers, the village window and the talks |

The server and all players need the same version.

1. **Keep a copy of your save.** The mod changes blocks and chests in your world.
2. Get the newest `kinandcraft_….zip` (Kin & Craft still has this internal ID) from the [releases](https://github.com/KennyG1990/kin-and-craft/releases). To make it yourself from the source,
   with the [simulation at the pinned revision](../../README.md#development-setup) already built:

   ```powershell
   python scripts/package.py <folder with SocietySim.Cli.dll>
   ```

   Then it lies in `run/package`.
3. Put it into the `Mods` folder of the server, and into the `Mods` folder of every player.
   It needs nothing else: the simulation is inside, and it runs with the same .NET as the game.
   Villagers also work in the trades of the other mods by the same maker, when these [bring a file for them](trades-from-mods.md).
4. Start the server. Everything begins by itself, and there is nothing to type. It writes `ModConfig/villagers.json` into its data folder:

   | Setting | What it does |
   | --- | --- |
   | `Enabled` | `false`: villagers stand still, and nobody can found a village. What is there stays. |
   | `Founders` | Who can found the village: `admins` (everybody with the privilege `controlserver`), or `everyone`. |
   | `Villages` | How many small [camps](camps.md) the world gets by itself. `2` at first. `0`: none, and people only come to be hired. |
   | `MostVillages` | How many villages there can be, with the camps. `8` at first. Everybody but an admin can found one. |
   | `Newcomers` | `true`: people come to the village on foot and look for a home. `false`: nobody comes by themselves. |
   | `MostVillagers` | How many villagers there can be in all villages together, with those who wait to be hired. `20` at first. Fewer cost the server less. |
   | `BringHouses` | `false`: a new camp has tools, bread and beds of hay, and builds even its first house from the land. Where fewer than twelve trees stand they bring one along all the same. `true`: they always do, and have a roof sooner. |
   | `MostTogether` | How many people one camp gets by itself. `24` at first. With more than twelve it only grows while there is food for all of them. |
   | `Children` | `true`: villagers become couples and have [children](families.md). `false`: nobody is born. |
   | `DaysToBirth`, `DaysToGrowUp` | How many days of the world each takes. `0` at first: a season. |
   | `CampsAreSafe` | `true`: nobody can open chests, sleep in beds, or break or build anything in a camp or its houses. `false`: camps are open to everybody. |
   | `ChestsNeedRank` | `true`: the shared chests of a village that a player founded open only for players whose [rank](ranks.md) allows it. `false`: they open for everybody. |
   | `Mods` | Which mods that work with the villagers are switched on. You need not write it here: an admin does it in the game, in the village window (K) on the page *Mods*. A mod that is off rests for everybody, and what is built with it stays. |

   The settings count from the next start.

Then go on with [your first evening](first-evening.md).

The simulation is a second program that the server starts beside itself. It ends with the server. A hosting company
that allows only the server itself will not run it. Villagers then make no decisions. The players are told so when they
join, and `server-main.log` says why.

## Who can do what

Everybody can talk with villagers and see the village window and the buildings. The founder may do everything. Other players
may do what their [rank](ranks.md) allows.

The village window is about the village where they stand. Further away it is the closest one that is theirs.

The founder presses **K**, chooses **Village** and then **Ranks and rights**.

Villagers do with chests, doors and land what the *founder* may do there in survival mode, whoever asks them. They leave
alone what somebody else has claimed, also when an admin founded the village.

## Who has to be there

Nobody in particular. The founder can be offline, and villagers go on with their work. The game itself only moves
creatures where some player keeps the land loaded, which is about as far as the server lets people see. When nobody
is that close, villagers rest, and go on when somebody comes. Time stands still on an empty server, so nobody misses a night.

## When the mod is missing once

Without this mod the game does not know what a villager is, and throws away everyone whose land it loads. That can happen when
the file is taken out, or does not load after an update of the game. The village keeps a copy of everybody who lives in
it. When the mod is back, they come back too, a few seconds after somebody is near the place where they were last: the same
people, with their work and what they carry. Somebody you never hired is not kept.

The world remembers what they did until its last save. Buildings, chests and agreements stay as they are.

## Get a newer version

Stop the server and keep a copy of its data folder. Delete the old file from `Mods` and put the new one there, for every player
too. The number in its name is another one, so both could lie there by mistake. Whoever still has the old one cannot join. Villagers go on with what they had begun.

There may be no way back: an older version cannot read what a newer one wrote. The villagers then stand still, look at them
to read why, and their record stays as it is. Put the newer file back, or your copy.

## From an older version

Up to 0.3.0-rc.6 the file was called `villagersample_….zip`. The world is converted by itself when it opens with a newer one:

1. Stop the server, and make a copy of its data folder.
2. Take `villagersample_….zip` out of the `Mods` folder of the server and of every player. With both files there the older version goes on alone, and `server-main.log` says so.
3. Put the new file in, and start the server. Everybody keeps their place, their house, their agreements and their work.

An older version cannot read the world afterwards. To go back, take the copy. The folder `ModData/villagersample` stays for that, and the new version does not use it.

## What stays off

[Free conversation](talking.md) with a language model works only when you play alone. On a server nothing is sent to one.

## Check it

```powershell
python -B tests/live/server.py <folder with SocietySim.Cli.dll>
python -B tests/live/players.py <folder with SocietySim.Cli.dll>
python -B tests/live/load.py <folder with SocietySim.Cli.dll> 3
```

Each starts a server of its own that only this computer can reach, with a world that is thrown away. The first one has a
house built while the founder is gone, and stops and kills the server on the way. The second one has two players
use the same village, and opens the world once without the mod. The third one measures what 1, 7 and 21 villagers cost the
server. Run it while the computer has nothing else to do.

`tests/live/newcomers.py` plays [the first evening](first-evening.md) in a world that the game generates: people come on foot, one is hired, and one
waits, is not hired and goes on.

`tests/live/weather.py` lets seven villagers work in the rain without their founder. `tests/live/update.py` takes two folders, an
older simulation and a newer one, and replaces one with the other in the middle of the work.

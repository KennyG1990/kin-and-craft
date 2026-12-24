# A village on a server

Several players can use one village. This guide is for whoever runs the server or opens their world to others.

> There is no release yet. Try it on a copy of your world first. See [what is proven and what is not](https://github.com/KennyG1990/vs-villagers/issues/253).

## Put it on

1. **Keep a copy of your save.** The mod changes blocks and chests in your world.
2. Make the file, with the [simulation at the pinned revision](../../README.md#development-setup) already built:

   ```powershell
   python scripts/package.py <folder with SocietySim.Cli.dll>
   ```

3. Put `run/package/villagersample_0.1.0.zip` into the `Mods` folder of the server, and into the `Mods` folder of every player.
   It needs nothing else: the simulation is inside, and it runs with the same .NET as the game.
4. Start the server. It writes `ModConfig/villagers.json` into its data folder:

   | Setting | What it does |
   | --- | --- |
   | `Enabled` | `false`: villagers stand still, and nobody can found a village. What is there stays. |
   | `Founders` | Who can found the village: `admins` (everybody with the privilege `controlserver`), or `everyone`. |
   | `Villages` | How many small [camps](camps.md) the world gets by itself. `2` at first. `0`: none, and people only come to be hired. |
   | `MostVillages` | How many villages there can be, with the camps. `8` at first. Everybody but an admin can found one. |
   | `Newcomers` | `true`: people come to the village on foot and look for a home. `false`: nobody comes by themselves. |
   | `MostVillagers` | How many villagers there can be in all villages together, with those who wait to be hired. `20` at first. Fewer cost the server less. |
   | `Children` | `true`: villagers become couples and have [children](families.md). `false`: nobody is born. |
   | `DaysToBirth`, `DaysToGrowUp` | How many days of the world each takes. `0` at first: a season. |
   | `CampsAreSafe` | `true`: nobody can open chests, sleep in beds, or break or build anything in a camp or its houses. `false`: camps are open to everybody. |
   | `MonstersHunt` | `true`: monsters and wild animals that villagers [run from](danger.md) also hunt them. `false` at first: they leave villagers alone. |

   The settings count from the next start.

Then go on with [your first evening](first-evening.md).

The simulation is a second program that the server starts beside itself. It ends with the server. A hosting company
that allows only the server itself will not run it. Villagers then make no decisions. The players are told so when they
join, and `server-main.log` says why.

## Who can do what

| | Everybody | Helpers | Founder |
| --- | --- | --- | --- |
| Talk with villagers, see the village window and the buildings | yes | yes | yes |
| Hire, send away, give work, ask for houses, name rooms | | yes | yes |
| Choose helpers | | | yes |

What a player types or opens is about the village where they stand. Further away it is the closest one that is theirs.

The founder types `/villagepact helper add <name>` and `/villagepact helper remove <name>`. `/villagepact helper` shows who
helps. The other player must have been on this server before.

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

Stop the server, keep a copy of its data folder, and put the new file into `Mods` in place of the old one, for every player
too. Villagers go on with what they had begun.

There may be no way back: an older version cannot read what a newer one wrote. The villagers then stand still, look at them
to read why, and their record stays as it is. Put the newer file back, or your copy.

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

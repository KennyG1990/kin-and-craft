# Villagers who choose their own work

A villager who lives in the village for good needs no orders. When they are free, they look at their own workplace and
see what is missing. See [how to agree on that](village-agreement.md).

| Trade | They keep in their store chest |
| --- | --- |
| Smith | 2 hammers |
| Wood cutter | 32 logs |
| Potter | 4 fired bowls |
| Glassmaker | 4 glass blocks |
| Cook | 4 bowls of a meal |
| Baker | 8 breads |
| Builder | They finish every house that was begun |

With less than that they make more, one order after another, with an hour of rest in between. The last two hours before
bed are their own. If something is missing they [fetch it from somebody else](shared-goods.md). If nobody has it they say
so once, and look again when the chests change or after five minutes.

## How much the village keeps

| Command | What it does |
| --- | --- |
| `/villagepact keep` | shows the numbers |
| `/villagepact keep baker 12` | bakers keep 12 breads |
| `/villagepact keep 0` | everybody works only when asked, and forgets what you asked for before |

The usual numbers are in `assets/villagersample/config/villagerstock.json`, so a content mod can patch them.

## Asking for something

`/villagepact baker` asks the nearest free baker. The same goes for `hammer`, `timber`, `potter`, `glass`, `cook` and `build`.
Somebody who is busy with their own work does yours next, up to nine times. If something is missing they keep your
order in mind and try again.

## Tired people

Every step of real work takes strength. Walking does not, nor does picking up what they felled or made, taking something out of a chest or putting it back. A baker has enough for about twenty orders, says so when none is left, and
goes on after a night in bed. A night gives back nearly all of it, enough for the next day. Every night counts, with or without work, if they slept at least half of it. It also counts
when you sleep yourself and the night passes before they reach their bed. A shift of eight hours has no night.
Somebody who is exhausted declines such a shift. They do agree to stay, and rest before they begin.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/village.py run/local-01/engine
```

Seven villagers with six trades get no orders at all. Each makes one thing, because the trial asks for a stock of one.

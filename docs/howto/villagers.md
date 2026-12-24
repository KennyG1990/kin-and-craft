# Getting to know a villager

Every villager has two to four traits, at least one good and one bad. They get them once and keep them.

| Good | Bad | Neither |
| --- | --- | --- |
| Quick on their feet: walks 20 % faster | Slow walker: walks 20 % slower | Night owl: goes to bed at about 1:00 |
| Hard worker: works 20 % faster | Easygoing: works 20 % slower | Early riser: goes to bed at about 20:00 |
| Short sleeper: 6 hours are enough | Long sleeper: needs 10 hours | |
| Friendly: greets everyone who comes by | Gruff: rarely says hello | |
| | Slow starter: works at half speed in the first hour after waking | |

The others sleep 8 hours from about 22:00. Everybody's bedtime is up to half an hour earlier or later than that,
so they do not all go to bed at once. Hot metal waits for nobody, so a smith hammers at the same speed as any other.

## Their character sheet

Everybody also brings these along. They are drawn once from who somebody is, and never change by themselves.

| | |
| --- | --- |
| **Experience** | Beginner, trained, skilled or master in the trade that they came with |
| **How they learn** | Quick, like most people, or slow |
| **A gift for each field of work** | Building, forestry, farming, cooking and baking, pottery, smithing, glassmaking, weaving, keeping animals, hunting, fighting. From "can never learn it" to "born for it" |
| **What they like and hate** | One field each. About one in eleven hates their own trade, and works in it all the same |
| **What they believe in** | One of six beliefs of this world, or nothing of the kind |

Everybody is good at something and bad at something. Nobody came with a trade that they have no gift for. Nearly half of them
have one or two fields that they can never learn.

Experience and gift show in how fast somebody works. A beginner takes about a sixth longer than somebody trained, and a master
who was born for the trade is a quarter faster. Whoever helps with something else, such as cutting grass or making boards,
goes by their gift for that.

> Not yet: nobody gets [better with practice](https://github.com/KennyG1990/vs-villagers/issues/174), nobody learns another trade, and likes and beliefs only show in what people say.

## Talking to them

Right-click a villager. The window has four tabs.

- **Talk:** choose a question with a click or with the number keys. The answers come from what the villager
  did and knows. "What does this village need?" gives you the goal of the village. In single player you can also ask in your
  own words, or talk about an agreement.
- **Person:** their traits, what they are doing, their bed, their workplace and their hours of sleep.
- **Abilities:** their character sheet.
- **Memories:** what they did, the latest first.

Press **K** for the goal of the village and a list of the villagers nearby who live in it. If another mod uses that key, choose one in the
controls. A click on a row shows the tabs of that villager, without the talk.

## Bedtime

A villager with an agreement for a bed goes there at their own hour, with or without work. They get up in the morning,
or when you give them an order. An order at night is worked on in the morning. If someone blocks or takes the
bed, they try again later, and less and less often.

## Changing the traits

They are in `assets/villagersample/config/villagertraits.json`, so a content mod can patch them. `walk` and `work` multiply the
speed, `morning` the speed in the first hour after waking, and `greet` how often they say hello. `sleep` is in hours. `bedtime` is
the hour, and may be above 24 for after midnight. `exclude` lists traits that nobody has together. Names and texts are in the
language files.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/people.py run/local-01/engine
```

One wood cutter works as a quick, then as a slow person, goes to bed and is woken. The report has screenshots of the windows.

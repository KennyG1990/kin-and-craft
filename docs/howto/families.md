# Families: couples, children and growing up

Villagers who live together can become a couple, have children, and see them grow up. It happens in camps and in villages of players.

## What it takes

1. **A couple.** A woman and a man who both came to stay, and who have lived in the same village for four days. Not everybody
   likes everybody. It is easier for people who believe the same, and harder for two who are gruff.
2. **The wish.** Everybody wants between no and four children. Both have to want one.
3. **A bed.** A child needs a free bed of its own under a roof. In your village they tell you when it is missing. Then a
   builder can [add a room to their house](bigger-houses.md). A camp does that by itself.
4. **Room on the server.** Children count for `MostVillagers`.

## One house

In a camp a couple moves into one house as soon as there is a bed for it, and their children follow. When no bed is free, somebody who
lives alone swaps with one of them. Nobody parts another couple for that. If there is no way at all, the camp adds a room.
In your village you give out the beds, so nobody moves unasked.

## From birth to a trade

| | From | What it does |
| --- | --- | --- |
| Baby | the birth | Lies in its bed. Its parents look after it, every other walk leads them there. |
| Small child | a quarter of the time | Walks about, plays, and sleeps in its bed at night. |
| Older child | half of the time | The same, and bigger. |
| Grown-up | the whole time | Takes up a trade and works like everybody else. |

A child has something of both parents and something of its own: how fast it learns, what it is good at, what it can never learn,
what it likes, and what it believes. While it plays it stands beside people at work, and that is what it may want to become. In
the end it chooses what it can and likes, what it has watched, and what the village lacks.

Brothers and sisters, and parents and children, never become a couple.

## For the server admin

In `ModConfig/villagers.json`:

| Setting | What it does |
| --- | --- |
| `Children` | `true`: villagers have children. `false`: nobody new is born. Children who are there already do not grow either. |
| `DaysToBirth` | How many days of the world until a child is born. `0` at first: a season, which is 27 days with the usual nine days a month. |
| `DaysToGrowUp` | How many days until it has grown up. `0` at first: a season. |

The time goes on while nobody is near. What has changed meanwhile shows when somebody comes.

## Ask them

"Who do you get along with?" They name their partner, their parents and their children.

## What is still missing

- The wish for a child is simple. The simulation [may decide it one day](https://github.com/KennyG1990/society-sim/issues/412).
- Children do not eat, and nobody carries a baby around.
- Children do not go to a school, and do not learn a trade before they are grown up.

## Check it

```powershell
python -B tests/live/families.py <folder with SocietySim.Cli.dll>
python -B tests/live/children.py <folder with SocietySim.Cli.exe>
```

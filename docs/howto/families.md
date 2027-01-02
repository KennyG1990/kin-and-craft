# Families: couples, children and growing up

Villagers who live together can become a couple, have children, and see them grow up. It happens in camps and in villages of players.

## What it takes

1. **A couple.** A woman and a man who both came to stay, and who have lived in the same village for four days. Not everybody
   likes everybody. It is easier for people who believe the same, and harder for two who are gruff.
2. **The wish.** Everybody wants between no and four children. Both have to want one. Ask one of them "Who do you get along with?", and
   they also say what they wish for, and what is in the way.
3. **A bed.** A child needs a free bed of its own under a roof. In your village they tell you when it is missing. Then a
   builder can [add a room to their house](bigger-houses.md). A camp does that by itself.
4. **Room on the server.** Children count for `MostVillagers`.

## Before the birth

- **They talk about it.** In the evening both go home, and the one who wants more children asks. The answer is yes, or "not yet" with a
  reason: somebody is hurt, a house is not finished, or the other one wants to think about it. Then they ask again after two or three days.
  The third time it is a yes.
- **The last three days.** The mother fells no trees, digs no stone and does not go out for grass. She does what there is to do at home.
- **The birth.** Two hours before, she goes home and waits beside the bed that is meant for the child. The father comes for the last half
  hour. When she cannot get there, because of a creature at the door for example, the child comes six hours later all the same.

## Who looks after a child

Somebody sits with a baby about every two and a half hours, and with a small child every six. That is the mother. When she does not come, the
father goes too, and when she is dead he goes at once. They finish the job they are at, and they take no new one before they have been
there. At night it is enough that one of them sleeps in the same house. An older child looks after itself.

## What a child needs

| Need | Goes down | Goes up |
| --- | --- | --- |
| Food | all day, to nothing in twenty hours | when somebody sits with it, or gives it something |
| Company | while nobody is near | while somebody is near, you too |
| Play | while it lies or waits | when it plays, and twice as fast with another child |

A child that can walk goes to its parents when it is hungry or alone, and to other children to play. A baby cries, and somebody comes. The
window of a child shows the three numbers, and it says itself what it lacks. When it lacks nothing it is happy.

Nobody takes food out of a chest for it yet, because nobody in a village eats yet.

## How it grew up

What a child had much or little of can change what it is like later. With much company many become friendly, and without it many become
gruff, or work hard and need nobody. Enough to eat makes people quick, and enough play makes them rise early or work hard. Nothing of it
is certain: brothers and sisters from one house are still different. Ask a grown-up about themselves, and they say how it was.

## When both parents are dead

Somebody of the village takes the child in, most often on the same day. Those who are closest are asked first: grown brothers and sisters,
and grandparents. Then come couples who want another child and have a bed for it. The longer a child is alone, the fewer reasons people
need. From then on they look after it, and it moves to their house as soon as it can walk and a bed is free there. The child never forgets
who its parents were, and who took it in.

## One house

In a camp a couple moves into one house as soon as there is a bed for it, and their children follow. When no bed is free, somebody who
lives alone swaps with one of them. Nobody parts another couple for that. If there is no way at all, the camp adds a room.
In your village you give out the beds, so nobody moves unasked.

## Whose house it is

In a camp a house belongs to the couple that sleeps in it, and to their children until they are grown up. The camp looks at it when something
has changed: a wedding, a birth, a new house, a death or somebody new.

- When two people from two houses become a couple, one of them moves. The bed that they leave is free for whoever comes next.
- Whoever lives with a family without being a part of it moves out as soon as a bed is free where no family lives. A grown child only does
  that when the parents need the bed.
- Of two couples in one house the second one takes an empty house.
- A family that needs one more bed gets a room more. Where the ground beside the house has no space for that, the camp builds a new house
  for all of them, and the old one is free for others.
- Somebody new goes where others live alone, then to an empty house, and to a family only when there is nothing else.

The map of the village says who lives in a house, and which one is empty.

What becomes of an empty house in a camp:

- It stays as long as people still come who need a bed. Then four free beds are enough, and what is more than that can go.
- When it has been empty for six days, the builder takes it down from the roof to the ground. The chests get everything, and the ground is free
  again. Where they have no earth to put in the place of a floor of boards, the floor stays.
- When a family finds no ground for a larger house, an empty house makes room for it after half a day.
- It stays when something lies in its chest, or when something stands in it that does not belong to the house, such as a barrel of yours. It also
  stays while the chests of the camp have no room for what comes out of it.

In your own village a house that you asked for is never taken down. You say what becomes of it.

## From birth to a trade

| | From | What it does |
| --- | --- | --- |
| Baby | the birth | Lies in its bed. Its mother comes to it, or its father. |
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
- Children do not eat out of the chests of the village, and nobody carries a baby around.
- Somebody who grew up here does not yet like those best who raised them.
- Children do not go to a school, and do not learn a trade before they are grown up.

## Check it

```powershell
python -B tests/live/families.py <folder with SocietySim.Cli.dll>
python -B tests/live/children.py <folder with SocietySim.Cli.exe>
```

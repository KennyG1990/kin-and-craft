# Guards

A guard lives in your village, walks around the houses and fights what comes near.

## Get one

A guard comes to be hired like [anybody else](first-evening.md): the fourth person who looks for a home in a new village is
one. You can also ask for one on the [hiring board](hiring-board.md), for example a night owl. They need a bed, and bring a
copper spear and their leather along. A guard has no workplace and gets no orders.

A [camp](camps.md) of four or more people has a guard too.

## What they do

- **Their round.** They walk about the village, outside the last houses, by night and in the rain as well.
- **The fight.** Whatever villagers [run from](danger.md#what-they-run-from) they go for, once it is within 24 blocks of them, or
  when somebody else runs from it anywhere in the village. Another guard who fights gets help from up to 40 blocks away.
  They follow it for up to 40 blocks, but not out of the village. Once a guard has hit it, it lets go of whom it was after
  and goes for the guard.
- **The news.** The founder and the helpers read what a guard has killed, and where.

Leather takes more than half off every bite and blow. A guard who knows how to fight hits harder: that is *Fighting* on the
character sheet.

One of them takes on a wolf or a weak drifter. A bear needs two or three. What is too strong for the guards who are close
enough they run from, like everybody else, and whoever is badly hurt runs too. With less than three fifths of their health they begin no new fight. Wounds heal by themselves within a day or two.

## The night

With one guard, everybody sleeps at night. The guard wakes up when somebody has to run. With two or more, half of them sleep
by day and watch at night, and rather those who go to bed late anyway. When you set somebody's bedtime yourself, that counts.

## What does not work yet

- Better weapons and armour out of a chest. They fight with what they brought.
- A gate or a tower to stand at, and a bow.
- In a temporal storm they stay inside like everybody else, and only fight what is right beside them.

## Check it

```powershell
python -B tests/live/guard.py <folder with SocietySim.Cli.dll>
```

It starts a server on this computer. A guard walks a round, kills a wolf that goes after the cook, and runs from a bear. Two of
them kill the bear, and one is awake at every hour. A drifter comes at night. In the end somebody without a way out hits back.

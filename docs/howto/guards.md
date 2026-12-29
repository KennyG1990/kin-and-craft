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
- **The news.** The founder and everybody with a rank read what a guard has killed, and where.
- **Light.** In a [camp](camps.md) a guard who is up in the dark carries a burning torch beside the spear. On the way they light one beside each
  front door, for up to six houses, and in the morning they put the rest back into a chest. The others make torches of two dry grass and a stick
  each, once everybody has a roof. A torch on a wall burns for two days. Rain puts out those that hang in it, and the guard lights them again.

Leather takes more than half off every bite and blow. A guard who knows how to fight hits harder: that is *Fighting* on the
character sheet.

One of them takes on a wolf or a weak drifter. A bear needs two or three. What is too strong for the guards who are close
enough they run from, like everybody else, and whoever is badly hurt runs too. With less than three fifths of their health they begin no new fight. Wounds heal by themselves within a day or two.

An [animal breeder](animals.md#guard-wolves) can raise wolves that go with the guards. Each of them counts as one guard more.

## An animal that comes back again and again

A wolf that lives where your people cut wood drives them home every time. Once the same animal has done that three times within
a day, a guard goes out and kills it, up to 64 blocks beyond the edge of the village (112 from its middle), by day and not in a storm.

They only go when they are strong enough. For two or three animals together or a bear it takes two or three guards, who wait for each other
before they come close. One alone leaves them be.
Until it is gone, and also in a village without a guard, people cut and plant trees somewhere else, 40 blocks and more away from it, as long as there
are any.

## Players who hurt villagers

Guards protect the village from players too. Who began, and how much it was, decides what happens. Whoever is hurt calls for
them, so they come from anywhere in the village, also out of bed. Only a storm keeps them in.

- **Somebody who does not belong to the village** hurts one of its people: the guards go for them at once, after the first blow.
- **Players with a rank** can have an accident. Whoever they hit says so, and nothing else happens. When they have taken
  10 points of health in all, half of what a villager has, the guards go for them too. A day without another blow, and it is
  forgotten.
- **Whoever kills a villager** has the guards after them at once, also as the founder.

A tame wolf of the village counts like one of its people here. It bites a player only when the guards go for them too.

They let go when the player is dead or far from the village, or two minutes after the last blow. After a death it takes ten.
The founder and everybody with a rank read whom the guards go for, and so does the player. Nobody goes for a player in creative or
spectator mode.

## The night

With one guard, everybody sleeps at night. The guard wakes up when somebody has to run. With two or more, half of them sleep
by day and watch at night, and rather those who go to bed late anyway. When you set somebody's bedtime or [day](days.md) yourself, that counts. When two
guards should sleep at the same time, one of them waits, and sleeps ten hours later.

**Duty comes first.** Sometimes a guard goes without sleep:

- **After an attack,** one who is alone stays up at night until a night was quiet, and sleeps in the morning when the
  others are up. By day only an attack that hurt somebody counts. Between 20:00 and 6:00 it is enough that somebody had to run.
- **Nobody leaves before the next one is up.** Whoever is badly hurt keeps no watch, so the other one does it alone.
- **It costs something.** After 20 hours without sleep they are worn out. They walk 15 % slower, notice danger from 16 blocks
  instead of 24, and hit with 80 % of their strength. An hour of sleep makes up for three hours awake.
- **It has an end.** After 40 hours they go to bed, whatever there is to do, and stay there for that night.
- **A night that all players sleep through** passes in seconds. It counts as sleep for everybody who had no watch.

Talk to them, and they say why they are still up. The founder and everybody with a rank read it once when a guard stays up.

**The gate is their job.** They open a [draw gate](draw-gate.md) in the morning, and shut and bar it in the evening.

## What does not work yet

- Better weapons and armour out of a chest. They fight with what they brought.
- A tower to stand at, and a bow.
- In a temporal storm they stay inside like everybody else, and only fight what is right beside them.

## Check it

```powershell
python -B tests/live/guard.py <folder with SocietySim.Cli.dll>
python -B tests/live/vigil.py <folder with SocietySim.Cli.dll>
python -B tests/live/grudge.py <folder with SocietySim.Cli.dll>
```

It starts a server on this computer. A guard walks a round, kills a wolf that goes after the cook, and runs from a bear. Two of
them kill the bear, and one is awake at every hour. A drifter comes at night. In the end somebody without a way out hits back.
In the second one a guard goes without sleep after an attack. The third one is about players: a stranger hits the cook once, and
the founder three times.

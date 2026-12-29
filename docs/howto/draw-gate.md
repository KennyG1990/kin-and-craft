# A draw gate

A gate of bars that goes straight up, click by click. You turn a winch by hand, or a windmill does it. Villagers open it in the morning, and shut
and bar it in the evening.

## Build one

1. Leave an opening in your wall, up to seven wide and six high. It needs as much free room above it as it is high, because the gate
   hangs there while it is open.
2. Fill the opening with **bars of a draw gate**. They have to make a whole rectangle.
3. Put a **gate winch** beside it on the inside, within six blocks. Leave a free place next to the winch, where somebody can stand.
4. Use the winch once. From then on the gate hangs on it. Each gate has one winch.

| Part | What it takes |
| --- | --- |
| Four bars | 7 boards, 2 nails and strips |
| Gate winch | 5 boards, 2 ropes, 1 wooden axle, 1 nails and strips |
| Three bars, lashed with rope | 8 boards, 1 rope |
| Gate winch, lashed with rope | 4 boards, 1 log, 2 ropes |

A gate three wide and three high takes nine bars. The last two rows need no metal, so you can have a gate before you have a smith.

## Use it

| What you do at the winch | What happens |
| --- | --- |
| Right click | The gate goes up, or down when it is up |
| Hold the right mouse button | You turn the crank. That is how it goes up without a windmill |
| Right click while it hangs halfway | It comes down |
| Shift and right click | You bar the gate, or take the bar away |

- It rises a quarter of a block with each click, and stays where it is when you let go.
- It comes down by its own weight, so you can always shut it, also without wind.
- It waits while somebody stands below it. Nobody gets crushed.
- A barred gate stays down, whatever turns the winch. In a village only the founder can bar it or take the bar away, and players whose [rank](ranks.md) allows it.
- When you break the winch the gate comes down. A new winch takes it over, with the bar when there is one.
- The gate obeys your claim: whoever may not use anything there cannot move it, also not with a winch that stands outside.

## Let a windmill do it

One end of the winch has a crank, and an axle goes into the other end. Lead the turning of a windmill there with wooden axles and
angled gears, as you would for a quern. Then one right click is enough. The more wind, the faster it goes up. When the wind drops
halfway, the gate waits for more wind, or for somebody at the crank.

## Villagers and the gate

As soon as a gate stands beside a winch, the villagers look after it. A guard does it. Without a guard who is up, somebody else goes. When everybody
sleeps and no guard is on watch, nobody gets up for somebody outside. So have a [guard](guards.md) for the night.

In a [camp](camps.md) they only do this for a gate in their own wall or beside their houses. A gate that a visitor puts up is left alone.

- **From 6:00 to 20:00** it is open.
- **In the evening** they wait until everybody is inside. Then they let it down and bar it.
- **At night** they open it for somebody of the village who is still outside, and for you when you stand within 24 blocks of it.
- **When something hunts within 24 blocks outside,** and not in a cave below, they shut it. If one of the village is closer to the gate than that, they
  let them in first.
- **What you do counts,** when you may open gates there. When you open or shut it yourself they leave it like that until the next morning or evening. If somebody is
  outside then, they only wait for an hour.

In a wall that you have built yourself, they take somebody for outside when the gate lies between that person and the middle of the
village. So put the gate where most people go in and out.

## Villagers build one

When a [camp](camps.md) puts a wall around itself, its gatehouse gets a draw gate where reeds grow. They cut the reeds by the water, twist rope out of them, and
lash the bars and the winch together. Nobody needs metal for that. Such a gate is three blocks wide and three high. Its bars go up through a gap in the floor into the
room above the gate, where you can see them hang. The winch stands on the ground inside.

Where no reeds grow, the gatehouse has doors of wood. How it is planned is in [wall kits](wall-kits.md).

## What does not work yet

- A gatehouse that has doors of wood keeps them, also when the community finds reeds later.
- Villagers do not build a windmill for their gate. Somebody turns the crank.
- A villager who is far away at night only finds the way home once the gate is open.

## Check it

```powershell
python -B tests/live/drawgate.py <folder with SocietySim.Cli.dll>
python -B tests/live/gatekeeper.py <folder with SocietySim.Cli.dll> <folder of a saved village with a wall>
python -B tests/live/gatekeeper.py <folder with SocietySim.Cli.dll> own
python -B tests/live/gatehouse.py <folder with SocietySim.Cli.dll> <folder of a saved camp near reeds>
```

Each starts a server on this computer. In the first a player works the gate, by hand and with an axle. In the next two the villagers do: those of a camp, and the guard of a player. In the last one a camp builds its gatehouse and then works the gate.

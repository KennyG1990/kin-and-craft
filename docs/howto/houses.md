# Letting a builder put up a house

A builder builds block by block, on foot and with real materials. They can think of a house themselves, or build one
after a plan that you choose.

## They think of the house

Ask "Could you build a house?", choose "Think of one yourself, and find a good place for it", and say for how many
people. Or enter `/villagepact home 4`, for one to six people. The builder then decides on their own:

1. Which rooms the household needs. Two people can live in one room. More people get a living room and bedrooms.
2. Which rooms from the [library](modules.md) these are, and how they join at their doorways.
3. Where the beds, the chests and the fireplace go. The first two people get a double bed, and every place in the room
   can still be reached.
4. Where the house stands. The ground there is level and free, and there is a way around it.

Before they say yes, they build the whole house once in their head, step by step. An idea that nobody could build or
live in is dropped. Every builder has their own taste, so two of them seldom have the same idea. It takes some seconds,
and then they say which rooms they have in mind and where the front door will be.

They do not dig, fill in ground or build upper floors yet. The floor is the ground as it was.

## You choose the plan and the place

The plans are drawn by hand. The first one is a small house with a bed, a chest and two windows.

1. Hire Thea the builder by [talking to them](talking.md), and put the materials into a chest in the village.
2. Choose "Could you build a house?" and then a plan.
3. Look at the ground where the door should be. The door will face you. The outline of the house follows your look, and
   the text below says whether it can stand there.
4. Right click to build it. Escape stops, and so does talking to somebody.

If something is in the way, the ground is not level or the place belongs to somebody else, the text says where. Nothing
is dug away or filled in. The builder also has to get around the house, so a place right at a drop, a bank or a ditch
of two blocks is refused.

## While they build

You can ask "How is the house coming along?", or tell them to stop. What stands already stays.

Before the first stone they think through the order of all parts, and keep to it. The builder takes as much as fits into their pack, builds from the ground up, brings back what is left and goes on
until the house stands. If something is missing they finish what they can, say what they need, and go on when it lies
in the chest. They stop in the evening and go on the next morning, also after the game was closed. When their
agreement ends, the house waits for the next one.

You may help and put in parts yourself. A builder who does not get any further brings the materials back, tells you
why, and tries again after five minutes.

A house from a plan with commands: look at the ground and enter `/villagepact house`, look at the chest and enter
`/villagepact supply`, stand near the builder and enter `/villagepact build`. Near the house, `/villagepact house cancel`
stops it.

| Part | What it can be made of |
| --- | --- |
| Walls | cobblestone, stone bricks, dry stone, mud bricks, packed dirt, planks, logs |
| Windows | glass blocks, or a wall block when there is no glass |
| Roof | any sloped roof block, with ridge blocks and inner and outer roof corners of the same kind |
| Door | a solid door |
| Furniture | beds and chests |
| Fireplace | dry grass and four pieces of firewood. The wood goes back into the chest |

Everything in a wall is of one kind. The builder takes the kind of which there is most, and the house keeps it.

## Drawing another plan

A plan is a JSON file in `assets/villagersample/config/villagerplans`. `levels` are the floors from the bottom to
the top, each with one line of signs per row from north to south. `signs` says what each sign means: a part from the
table, and the side it faces. A dot is empty, and `"` is the other half of a bed or a door. The offline test `places`
builds every plan in all four directions and says which piece nobody could reach.

## Trying it in the game

```powershell
$env:VS_EDITOR_HOME = 'the published stable editor'
python -B tests/live/house.py run/local-01/engine
python -B tests/live/housetalk.py run/local-01/engine
python -B tests/live/home.py run/local-01/engine 4
```

The first trial builds the small house, closes the game in the middle of it, and leaves out the door at first. Then it gives
up a second house while the builder works on it. In the second one the player asks for the house, shows the place, and
stops the builder. In the third one the builder thinks of a house for four and builds it. Without the game,
`dotnet run --project tests/modules -c Release -- Villagers/assets/villagersample/config/villagermodules --homes 3` lets three villagers of every
style think of houses for one to six people, and checks each of them.

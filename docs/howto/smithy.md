# The smithy of a camp

When a smith lives in a camp and 20 nuggets or bits of copper lie in its chests, the builder puts up a smithy: a forge, a fire for the crucible, an anvil,
a mold and three chests under one roof. The forge, the anvil, the mold, the tongs and the crucible came with them when they settled there.

## What the smith makes

They make the tool that nobody has any more, in this order:

1. A hammer, while the old one still lasts for one more tool. Without a hammer there is no other tool.
2. A felling axe.
3. A saw.
4. A pickaxe.

A tool counts as gone when it has eight uses left or fewer. When all four are there, the smith helps the others.

## What it takes

Each tool takes 20 nuggets or bits of copper, 10 pieces of charcoal, one piece of firewood and a stick. The copper comes from the ground and from the
[mine](mines.md), and the charcoal from the [pit of the wood cutter](charcoal.md). The smith fetches all of it out of the chests of the camp.

They melt the copper, pour it, heat the ingot and forge it with blows that follow the rules of the anvil, as you would. An axe takes about 36 blows
and a saw about 63, and each blow wears the hammer once. When the copper gets cold before they are done, they make bits of it and begin again.

In your own village a smith does the same. They also make the copper hammers that you ask for, and you can give them [a workplace](workplaces.md).

For developers: `Hammering.cs` finds the blows for any shape out of one ingot. `tests/live/smithy.py` has the anvil of the game check them for each recipe.

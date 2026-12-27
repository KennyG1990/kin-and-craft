# A trade from your own mod

Your mod adds things to the game, and villagers can make them. All it needs is one small file in your mod. You write no code, and
your mod works the same without this one.

This is for the mods by the maker of this one: Atlas Core, RopeWerks, Horizons & Hulls, and every later one with `"authors": ["Moshine"]` in
its `modinfo.json`. Villagers leave the files of all other mods alone, and the log of the server says so.

## The file

Put it into `assets/<your mod>/config/villagertrades/`. The name of the file is up to you.

```json
{
  "trade": "ropemaker",
  "name": "rope maker",
  "doing": "making rope",
  "skill": "cloth",
  "makes": [
    { "code": "coil-flax", "keep": 8 },
    { "code": "coil-reed", "keep": 4 },
    "game:rope"
  ]
}
```

| | |
|---|---|
| `trade` | The word that the village keeps for this trade. Small letters only, 24 at most. Do not change it later: whoever has learned the trade is known by it. |
| `name` | What players read, such as "rope maker". No two trades can have the same name. You may change it. Without it the trade goes by its word. |
| `doing` | What players read about the work, in up to 48 letters. Without it, "working as a rope maker". |
| `skill` | The gift that makes them better at it: `building`, `wood`, `farming`, `kitchen`, `clay`, `metal`, `glass`, `cloth`, `animals`, `hunting` or `fighting`. Without it, `building`. |
| `makes` | What they make. `keep` is how many of it the village wants to have in its chests, 1 if you leave it out. A code without a mod in front is one of your mod. |

That is all. What a thing is made of, which tools it takes and how much they wear, people read out of your recipe for the crafting
grid. When you change the recipe they follow it.

## More work for a trade that is there already

Use the word of that trade, and leave out everything but `makes`:

```json
{ "trade": "smith", "makes": [ { "code": "hinge", "keep": 2 } ] }
```

It works for `builder`, `arborist` (the wood cutter), `potter`, `glass`, `cook`, `baker`, `smith` and `breeder`. They do it on top of
their own work. In a player's village the builder does it when nothing is to be built.
Two mods can also add to the same new trade.

## What they do with it

- Somebody with your trade comes to be hired like anybody else, a hiring board can ask for one, and a child can grow up to be one.
- In a village of a player they work at one chest. They take one that has something in it that they need, or an empty one. When it is gone they take another one.
- They make first what is missing most, and stop when there is enough of everything.
- Whatever lies in the chests of the village counts, and they bring the parts together. Tools are the exception: when a recipe takes a
  hammer and a chisel, both have to lie in the same chest.
- They also make the parts, when the crafting grid does that: rope out of reeds before the coil out of rope.
- They cut reeds and papyrus for it, and gather sticks, stones and flint. The rest has to lie in a chest of the village.

## When it does not work

The log of the server says for each file what came of it. Look for lines with `Villagers:`.

```
Villagers: there can be a rope maker now, from ropewerks. They make ropewerks:coil-flax, ropewerks:coil-reed
Villagers: nobody can make ropewerks:coil-gold, because there is no ropewerks:coil-gold in the game.
```

What is wrong with one product does not stop the others. People cannot follow a recipe

- that is not one of the crafting grid, such as one for the anvil, the barrel or clay forming,
- that only a class with a certain trait knows,
- that gives something back, such as an empty bucket,
- that asks for more than the kind of a thing, such as what is in a jar,
- or that needs in the end what it makes.

## The switch of your mod

An admin can switch your mod off, on the page *Mods* of the village window. Then it has to rest for everybody: villagers do not use it, and
players cannot make anything new with it. What is built already stays. That only works when your mod asks for its switch, and it takes three
small steps.

1. **Say that you ask.** Put a file into `assets/<your mod>/config/villagerlink.json`. The text is what players read on the page, in up to
   160 letters. A mod that brings no trade can have this file too, such as one that other mods stand on.

   ```json
   { "about": "Ropes, chains and winches with real weight." }
   ```

2. **Ask in your code**, in `Start` or later, on both sides. You need no reference to this mod. Without it nothing is there to ask, and
   your mod is on.

   ```csharp
   static bool Rests(ICoreAPI api) => api.ObjectCache.TryGetValue("villagers.off", out var off) && off is string[] mods && mods.Contains("yourmod");
   ```

   Register your blocks, items and entities all the same, or what stands in the world would be lost. Leave out what makes them do
   something: forces, ticks and what happens at a click.

3. **Take your recipes away** with a patch. While your mod rests, the world has the setting `villagersOff-<your mod>`.

   ```json
   [ { "op": "add", "path": "/0/enabled", "value": false, "file": "yourmod:recipes/grid/coil.json",
       "condition": { "when": "villagersOff-yourmod", "isValue": "true" },
       "dependsOn": [ { "modid": "villagersample" } ] } ]
   ```

   The number in `path` counts the recipes in that file, from 0. For a file with only one recipe that is not in `[ ]` the path is `/enabled`.

- A change counts from the next start of the server. Until then everything goes on as before.
- When your mod needs another one that is switched off, yours is off too, and the page says why.
- Without the file from step 1 your mod has no switch. It is always on, and the page says so.
- The id of your mod and the name of its folder in `assets` have to be the same.
- When something in your files is wrong, the page shows it in red.

## Without your mod

When a server takes your mod out, whoever has your trade goes on living in the village and helps the others. When it comes back they
go on with their trade, at the same chest.

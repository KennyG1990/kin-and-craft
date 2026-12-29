"""Writes the blocks, shapes and recipes of the fishpond (#700): python -B scripts/fishpond.py

The wall (kuapa) is laid of stones without mortar, so no block of it is a plain cube. Single stones stand out of it, and each block has three looks that take turns.
The gate (makaha) is a frame with upright slats. Its look tells how wide the slots are, whether weed hangs in it, and whether it is frozen.
"""
import random

from drawgate import NEVER, SOUNDS, box, shape, write

ROCKS = ["andesite", "basalt", "bauxite", "chalk", "chert", "claystone", "conglomerate", "granite", "kimberlite", "limestone", "peridotite", "phyllite", "sandstone", "shale", "slate", "suevite"]
SIDES = {"north": 0, "east": 270, "south": 180, "west": 90}


def stone(name, a, b, texture):
    """A stone that shows the part of the pattern where it lies, so that it belongs to the wall behind it."""
    (x, y, z), (X, Y, Z) = a, b
    c = lambda v: max(0, min(16, v))  # noqa: E731
    uv = {"north": [c(16 - X), c(16 - Y), c(16 - x), c(16 - y)], "south": [c(x), c(16 - Y), c(X), c(16 - y)], "east": [c(16 - Z), c(16 - Y), c(16 - z), c(16 - y)],
          "west": [c(z), c(16 - Y), c(Z), c(16 - y)], "up": [c(x), c(z), c(X), c(Z)], "down": [c(x), c(16 - Z), c(X), c(16 - z)]}
    # Where a stone only stands out by a little, its narrow faces would show nothing of the pattern.
    uv = {side: [u, v, U if U - u > .3 else u + 1, V if V - v > .3 else v + 1] for side, (u, v, U, V) in uv.items()}
    return {"name": name, "from": [*a], "to": [*b], "faces": {side: {"texture": "#" + texture, "uv": u} for side, u in uv.items()}}


def standing_out(rnd, count, out, texture="stone"):
    """Stones that look out of the four sides."""
    all_ = []
    for n in range(count):
        side, wide, high = rnd.randrange(4), rnd.choice((4, 5, 6, 7)), rnd.choice((3, 4, 5))
        at, y, by = rnd.randint(0, 16 - wide), rnd.randint(0, 15 - high), round(rnd.uniform(.35, out), 2)
        a, b = {0: ((at, y, -by), (at + wide, y + high, 2)), 1: ((14, y, at), (16 + by, y + high, at + wide)), 2: ((at, y, 14), (at + wide, y + high, 16 + by)), 3: ((-by, y, at), (2, y + high, at + wide))}[side]
        all_.append(stone(f"out{n}", a, b, texture))
    return all_


def loose(look, cracked):
    rnd = random.Random(10 * look + cracked)
    if not cracked:
        return [stone("wall", (0, 0, 0), (16, 16, 16), "stone")] + standing_out(rnd, 11, 1.1)
    # Stones are missing at the top, and one of the sides has a hole.
    top = [stone(f"top{x}{z}", (x, 11, z), (x + 8, 11 + rnd.choice((2, 3, 5)), z + 8), "stone") for x in (0, 8) for z in (0, 8)]
    return [stone("wall", (0, 0, 1.5), (16, 11, 14.5), "stone"), stone("low", (0, 0, 0), (16, 5, 16), "stone")] + top + standing_out(rnd, 5, 1.4)


def rubble(look, cracked):
    """What fills the wall between its two faces: gravel, broken coral, and stones that lie as they fell."""
    rnd = random.Random(100 + 10 * look + cracked)
    high = 9 if cracked else 13
    out = [stone("fill", (0, 0, 0), (16, high, 16), "gravel")]
    for n in range(5 if cracked else 9):
        x, z, w, d, h = rnd.randint(0, 10), rnd.randint(0, 10), rnd.randint(4, 6), rnd.randint(4, 6), rnd.uniform(1.2, 3.2)
        out.append({**stone(f"piece{n}", (x, high - 1, z), (x + w, round(high + h, 2), z + d), "coral" if n % 3 == 0 else "stone"), "rotationOrigin": [x + w / 2, high, z + d / 2], "rotationY": rnd.choice((-20, -10, 15, 25))})
    return out + standing_out(rnd, 5, .9, "stone")


def cap(look, cracked):
    """Large flat stones to walk on. They reach over the edge a little."""
    rnd = random.Random(200 + 10 * look + cracked)
    cut = rnd.choice((5, 6, 9, 10))
    slabs = [((-.8, 12, -.8), (cut - .25, 16, 16.8)), ((cut + .25, 12, -.8), (16.8, 15.7, 8.6)), ((cut + .25, 12, 9), (16.8, 16, 16.8))]
    if cracked:
        slabs = [((-.8, 11, -.8), (cut - .6, 14.6, 16.8)), ((cut + .9, 11.4, .5), (15.5, 15.2, 7.6))]
    return [stone("wall", (0, 0, 0), (16, 12, 16), "stone")] + [stone(f"slab{n}", a, b, "flat") for n, (a, b) in enumerate(slabs)] + standing_out(rnd, 5, .8)


def daub(look, cracked):
    """The same wall with clay in all its joints."""
    rnd = random.Random(300 + 10 * look + cracked)
    out = [stone("wall", (0, 0, 0), (16, 16, 16), "stone")]
    for n in range(4 if cracked else 9):
        side, wide, high = n % 4, rnd.choice((7, 9, 11)), rnd.choice((5, 7, 9))
        at, y = rnd.randint(0, 16 - wide), rnd.randint(0, 16 - high)
        a, b = {0: ((at, y, -.4), (at + wide, y + high, 1)), 1: ((15, y, at), (16.4, y + high, at + wide)), 2: ((at, y, 15), (at + wide, y + high, 16.4)), 3: ((-.4, y, at), (1, y + high, at + wide))}[side]
        out.append(stone(f"clay{n}", a, b, "clay"))
    return out + standing_out(rnd, 4, .9)


SLOTS = {"narrow": [2.3 + 1.95 * n for n in range(6)], "standard": [3.1 + 2.95 * n for n in range(4)], "wide": [5.1, 9.5]}


def gate(slot, state):
    """It lies along x and reaches half a block above the water, where the two upper beams hold the slats."""
    rnd = random.Random(slot + state)
    out = [box(f"post{n}", (x, 0, 6), (x + 2, 25 - n, 10), "wood") for n, x in enumerate((0, 14))]
    out += [box("sill", (2, 0, 6.6), (14, 1.6, 9.4), "wood"), box("beam-front", (-.4, 19, 5), (16.4, 21.2, 6.4), "wood"), box("beam-back", (-.4, 19, 9.6), (16.4, 21.2, 11), "wood"), box("beam-low", (2, 13.6, 6.2), (14, 15, 7.3), "wood")]
    for n, x in enumerate(SLOTS[slot]):
        high = 22.4 + rnd.choice((0, .6, 1.2, 1.9))
        out.append(box(f"slat{n}", (x, 1.6, 7.3), (x + 1.4, high, 8.7), "slat"))
        out.append(box(f"tie{n}", (x - .25, 13.3, 6), (x + 1.65, 15.3, 8.9), "rope"))
    for n, x in enumerate((-.2, 13.8)):
        out += [box(f"lash{n}-{k}", (x, y, 4.8), (x + 2.4, y + .7, 11.2), "rope") for k, y in enumerate((19.2, 20.1))]
    if state == "weedy":
        for n in range(5):
            x, high = rnd.uniform(1, 11), rnd.uniform(7, 13)
            quad = {"from": [round(x, 2), 1, 5.2 if n % 2 else 10.8], "to": [round(x + 5, 2), round(1 + high, 2), 5.2 if n % 2 else 10.8]}
            out.append({"name": f"weed{n}", **quad, "shade": False, "faces": {side: {"texture": "#weed", "uv": [n * 2, 0, n * 2 + 5, 12]} for side in ("north", "south")}, "rotationOrigin": [x + 2, 1, 8], "rotationY": rnd.choice((-14, 0, 12))})
    if state == "iced":
        out += [box("ice", (1.5, 9, 5), (14.5, 14.6, 11), "ice"), box("floe", (-.01, 12, 1), (16.01, 14.2, 15), "ice")]
        out += [box(f"icicle{n}", (x, 15, 5.2), (x + .8, 19, 6), "ice") for n, x in enumerate((3, 6.4, 8.3, 12))]
    return out


def algae(look):
    """Tufts of weed that lean in all directions, close to the floor."""
    rnd = random.Random(400 + look)
    out = []
    for n in range(7):
        x, z, wide, high, u = rnd.uniform(0, 9), rnd.uniform(3, 13), rnd.uniform(5, 8), rnd.uniform(4, 9), rnd.randint(0, 7)
        out.append({"name": f"tuft{n}", "from": [round(x, 2), 0, round(z, 2)], "to": [round(x + wide, 2), round(high, 2), round(z, 2)], "shade": False, "climateColorMap": "climatePlantTint", "rotationOrigin": [round(x + wide / 2, 2), 0, round(z, 2)], "rotationY": rnd.choice((-67.5, -45, -22.5, 0, 22.5, 45, 67.5, 90)),
                    "faces": {side: {"texture": "#weed", "uv": [u, round(16 - high, 2), round(u + wide, 2), 16], "windMode": [2, 2, 0, 0]} for side in ("north", "south")}})
    return out


KINDS = {"loose": loose, "rubble": rubble, "cap": cap, "daub": daub}
LEAK = {"loose": (1, 1), "rubble": (.8, 2), "cap": (.5, 2), "daub": (.03, 1.5)}  # How easily the sea comes through, and how much of a storm it takes.


def main():
    for kind, draw in KINDS.items():
        for cracked in (0, 1):
            for look in range(3):
                write(f"shapes/block/fishpond/{kind}-{'cracked' if cracked else 'whole'}{look}.json", shape(draw(look, cracked)))
    for slot in SLOTS:
        for state in ("clear", "weedy", "iced"):
            write(f"shapes/block/fishpond/gate-{slot}-{state}.json", shape(gate(slot, state)))
    stones = {"stone": {"base": "game:block/stone/drystone/{rock}1", "alternates": [{"base": f"game:block/stone/drystone/{{rock}}{n}"} for n in range(2, 9)]}, "flat": {"base": "game:block/stone/rock/{rock}1"},
              "gravel": {"baseByType": {"*-kimberlite": "game:block/stone/gravel/andesite", "*-suevite": "game:block/stone/gravel/granite", "*": "game:block/stone/gravel/{rock}"}}, "coral": {"base": "game:block/creature/aquatic/coral/cobble/coral1"}, "clay": {"base": "game:block/soil/cob/normal1"}}
    write("blocktypes/kuapa.json", {
        "code": "kuapa", "class": "kinandcraft.PondWall", "variantgroups": [{"code": "kind", "states": [*KINDS]}, {"code": "state", "states": ["whole", "cracked"]}, {"code": "rock", "states": ROCKS}],
        "creativeinventory": {"general": ["*-whole-*"], "construction": ["*-whole-*"]},
        "attributesByType": {f"*-{kind}-{state}-*": {"pond": {"leak": min(1, leak * (1 if state == "whole" else 1.5)), "hold": hold if state == "whole" else hold / 3}, "mapColorCode": "settlement", "handbook": {"groupBy": [f"kuapa-{kind}-*"]}} for kind, (leak, hold) in LEAK.items() for state in ("whole", "cracked")},
        "shapebytype": {f"*-{kind}-{state}-*": {"base": f"block/fishpond/{kind}-{state}0", "alternates": [{"base": f"block/fishpond/{kind}-{state}{n}"} for n in (1, 2)]} for kind in KINDS for state in ("whole", "cracked")},
        "textures": stones, "drawtype": "JSON", "blockmaterial": "Stone", "resistance": 3, "replaceable": 90, "requiredMiningTier": 0, "lightAbsorption": 99, "materialDensity": 2400,
        "sidesolid": {"all": True}, "sideopaquebytype": {"*-loose-whole-*": {"all": True}, "*-daub-*": {"all": True}, "*": {"all": False}}, "faceCullMode": "NeverCull",
        # A sound one comes back as it is. What is left of a cracked one is less than it took, and mending it takes two stones.
        "dropsByType": {"*-rubble-cracked-*": [{"type": "item", "code": "game:stone-{rock}", "quantity": {"avg": .5}}],
                        "*-cracked-*": [{"type": "item", "code": "game:stone-{rock}", "quantity": {"avg": 2}}],
                        "*": [{"type": "block", "code": "kinandcraft:kuapa-{kind}-whole-{rock}"}]},
        "sounds": {"walk": "game:walk/stone", "place": "game:block/rock-break-pickaxe", "byTool": {"Pickaxe": {"hit": "game:block/rock-hit-pickaxe", "break": "game:block/rock-break-pickaxe"}}},
        "heldTpIdleAnimation": "holdbothhandslarge", "heldRightReadyAnimation": "heldblockready", "heldTpUseAnimation": "twohandplaceblock",
        "tpHandTransform": {"translation": {"x": -1.23, "y": -.91, "z": -.8}, "rotation": {"x": -2, "y": 25, "z": -78}, "scale": .4}})
    looks = {f"*-{slot}-{state}-{side}": {"base": f"block/fishpond/gate-{slot}-{state}", "rotateY": turn} for slot in SLOTS for state in ("clear", "weedy", "iced") for side, turn in SIDES.items()}
    write("blocktypes/makaha.json", {
        "code": "makaha", "class": "kinandcraft.FishGate", "entityClass": "kinandcraft.FishGate", "behaviors": [{"name": "HorizontalOrientable", "properties": {"dropBlockFace": "north"}}],
        "variantgroups": [{"code": "slot", "states": [*SLOTS]}, {"code": "state", "states": ["clear", "weedy", "iced"]}, {"code": "side", "states": [*SIDES]}],
        "creativeinventory": {"general": ["*-clear-north"], "decorative": ["*-clear-north"]}, "attributes": {"handbook": {"groupBy": ["makaha-*"]}}, "shapebytype": looks,
        "textures": {"wood": {"base": "game:block/wood/debarked/veryaged"}, "slat": {"base": "game:block/wood/debarked/aged"}, "rope": {"base": "game:block/cloth/reedrope"}, "weed": {"base": "game:block/plant/aquatic/seaweed/section1"}, "ice": {"base": "game:block/liquid/ice/lake1"}},
        "drops": [{"type": "block", "code": "kinandcraft:makaha-{slot}-clear-north"}], "blockmaterial": "Wood", "resistance": 3, **NEVER,
        "collisionSelectionBoxByType": {"*-north": {"x1": 0, "y1": 0, "z1": .35, "x2": 1, "y2": 1.4, "z2": .65}, "*-south": {"x1": 0, "y1": 0, "z1": .35, "x2": 1, "y2": 1.4, "z2": .65}, "*": {"x1": .35, "y1": 0, "z1": 0, "x2": .65, "y2": 1.4, "z2": 1}},
        "sounds": SOUNDS})
    for look in range(3):
        write(f"shapes/block/fishpond/algae{look}.json", shape(algae(look)))
    write("blocktypes/pondalgae.json", {
        "code": "pondalgae", "class": "kinandcraft.PondAlgae", "shape": {"base": "block/fishpond/algae0", "alternates": [{"base": f"block/fishpond/algae{n}"} for n in (1, 2)]}, "drawtype": "JSON", "renderpass": "OpaqueNoCull", "blockmaterial": "Plant",
        "textures": {"weed": {"base": "game:block/plant/aquatic/seaweed/top1"}}, "resistance": .4, "collisionbox": None, "selectionbox": {"x1": .05, "y1": 0, "z1": .05, "x2": .95, "y2": .35, "z2": .95}, **{**NEVER, "materialDensity": 200}, "replaceable": 3000,
        "drops": [{"type": "item", "code": "kinandcraft:algae", "quantity": {"avg": 1.5, "var": .5}}], "sounds": {"place": "game:block/plant", "break": "game:block/plant", "hit": "game:block/plant"}})
    write("itemtypes/algae.json", {
        "code": "algae", "texture": {"base": "game:block/plant/aquatic/seaweed/top2"}, "maxstacksize": 64, "materialDensity": 300, "creativeinventory": {"general": ["*"], "items": ["*"]},
        "attributes": {"fertilizerProps": {"n": 14, "p": 5, "k": 16}, "fertilizerTextureCode": "compost"}})
    write("itemtypes/dipnet.json", {
        "code": "dipnet", "shape": {"base": "game:item/tool/bugnet"}, "textures": {"metal": {"base": "game:block/wood/debarked/aged"}, "net": {"base": "game:block/cloth/linen/net"}},
        "maxstacksize": 1, "durability": 120, "creativeinventory": {"general": ["*"], "items": ["*"], "tools": ["*"]}, "heldTpHitAnimation": "bugnet", "combustibleProps": {"burnTemperature": 600, "burnDuration": 10},
        "guiTransform": {"rotation": {"x": -35, "y": -127, "z": -161}, "origin": {"x": 1.6, "y": 0, "z": .5}, "scale": 1.24}, "tpHandTransform": {"translation": {"x": -1.3, "y": -1.36, "z": -.87}, "rotation": {"x": -180, "y": -1, "z": -1}, "scale": .57},
        "groundTransform": {"rotation": {"x": 73, "y": 0, "z": 0}, "origin": {"x": .5, "y": -.2, "z": .6}, "scale": 2.85}})
    stick, rope, plank = {"type": "item", "code": "game:stick"}, {"type": "item", "code": "game:rope"}, {"type": "item", "code": "game:plank-*"}
    grid = lambda pattern, ingredients, code, count=1: {"ingredientPattern": pattern, "width": max(map(len, pattern.split(","))), "height": len(pattern.split(",")), "ingredients": ingredients, "output": {"type": "block", "code": "kinandcraft:" + code, "quantity": count}}  # noqa: E731
    rock = {"type": "item", "code": "game:stone-*", "name": "rock", "allowedVariants": ROCKS}
    write("recipes/grid/fishpond.json", [
        grid("SSS,SSS,SSS", {"S": rock}, "kuapa-loose-whole-{rock}", 2),
        grid("SGS,GSG,SGS", {"S": rock, "G": {"type": "block", "code": "game:gravel-*"}}, "kuapa-rubble-whole-{rock}", 6),
        grid("SSS,WWW", {"S": {"type": "item", "code": "game:stone-*"}, "W": {"type": "block", "code": "kinandcraft:kuapa-loose-whole-*", "name": "rock"}}, "kuapa-cap-whole-{rock}", 3),
        grid("CWC", {"W": {"type": "block", "code": "kinandcraft:kuapa-loose-whole-*", "name": "rock"}, "C": {"type": "item", "code": "game:clay-*"}}, "kuapa-daub-whole-{rock}", 1),
        grid("RPR,SSS,PSP", {"R": rope, "P": plank, "S": stick}, "makaha-standard-clear-north"),
        grid("RPR,SSS,PSP", {"R": rope, "P": {"type": "block", "code": "game:log-placed-*-ud"}, "S": stick}, "makaha-standard-clear-north", 2),
        {**grid("SRS,_S_,_S_", {"S": stick, "R": rope}, ""), "output": {"type": "item", "code": "kinandcraft:dipnet"}}])


if __name__ == "__main__":
    main()

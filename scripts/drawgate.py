"""Writes the shapes and blocks of the draw gate (#592): python -B scripts/drawgate.py

The bars have twelve looks: "full" for the middle of the gate, "foot" for its lowest row, "head" for what looks out above. The number is by how many quarters of a block they stand higher.
What is on them moves up with them, so that the gate looks like one thing that rises.
"""
import json
from pathlib import Path

HOME = Path(__file__).resolve().parents[1] / "Villagers/assets/kinandcraft"
SIDES = {"north": 0, "east": 270, "south": 180, "west": 90}


def box(name, a, b, texture, **more):
    """One cuboid. The pattern on it goes along its longer side."""
    (x, y, z), (X, Y, Z) = a, b
    size = dict(north=(X - x, Y - y), south=(X - x, Y - y), east=(Z - z, Y - y), west=(Z - z, Y - y), up=(X - x, Z - z), down=(X - x, Z - z))
    faces = {}
    for side, (w, h) in size.items():
        flat = w > h
        faces[side] = {"texture": "#" + texture, "uv": [0, 0, min(16, h if flat else w), min(16, w if flat else h)], **({"rotation": 90} if flat else {})}
    return {"name": name, "from": [*a], "to": [*b], "faces": faces, **more}


def bars(kind, by):
    """What one block shows. Inside the gate the pattern comes back after each block, and by is where it begins."""
    low, high = (4 * by, 16) if kind == "foot" else (0, 4 * by) if kind == "head" else (0, 16)
    out = []
    for n, x in enumerate((1, 5, 9, 13)):
        start = low
        if kind == "foot":
            out += [box(f"point{n}", (x + .5, low, 7.5), (x + 1.5, low + 2, 8.5), "iron"), box(f"tip{n}", (x + .1, low + 2, 7.1), (x + 1.9, low + 4, 8.9), "iron")]
            start = low + 4
        if start < high:
            out.append(box(f"beam{n}", (x, start, 7), (x + 2, high, 9), "wood"))
    for g in (5, 13):
        for y in (g + 4 * by - 16, g + 4 * by):
            if low <= y and y + 2 <= high:
                out.append(box(f"across{y}", (0, y, 6.5), (16, y + 2, 9.5), "wood"))
                out += [box(f"nail{y}-{n}", (x + .5, y + .5, 6.2), (x + 1.5, y + 1.5, 9.8), "iron") for n, x in enumerate((1, 5, 9, 13))]
    return out


def winch(turn):
    """The drum lies from north to south. The axle comes in from the north, and the crank is in the south."""
    out = []
    for n, z in enumerate((1.5, 11.5)):
        out += [box(f"base{n}", (2, 0, z), (14, 2, z + 2), "wood"), box(f"post{n}", (6.5, 2, z), (9.5, 10.5, z + 2), "wood")]
        out += [box(f"brace{n}-{k}", (x, 1.5, z + .3), (x + 1.4, 7.5, z + 1.7), "wood", rotationOrigin=[x + .7, 1.5, z + 1], rotationZ=r) for k, (x, r) in enumerate(((2.6, -32), (12, 32)))]
    out += [box("beam-west", (3, .2, 3.5), (5, 1.8, 11.5), "wood"), box("beam-east", (11, .2, 3.5), (13, 1.8, 11.5), "wood")]
    middle = [8, 8, 8]  # Where an axle of the game turns.
    for k in range(2):
        out.append(box(f"drum{k}", (5.8, 5.8, 3.5), (10.2, 10.2, 11.5), "wood", rotationOrigin=middle, rotationZ=45 * k + 22.5 * turn))
        out.append(box(f"rope{k}", (5.3, 5.3, 5), (10.7, 10.7, 10), "rope", rotationOrigin=middle, rotationZ=45 * k + 22.5 * turn))
    out.append(box("pin", (7.2, 7.2, 0), (8.8, 8.8, 15), "iron", rotationOrigin=middle, rotationZ=90 * turn))
    out.append(box("arm", (7.3, 7.3, 13.6), (8.7, 13.3, 14.8), "iron", rotationOrigin=middle, rotationZ=90 * turn))
    out.append(box("handle", (7.4, 12, 14.8), (8.6, 13.2, 16), "wood", rotationOrigin=middle, rotationZ=90 * turn))
    # The pawl that clicks.
    out.append(box("pawl", (9.5, 9.8, 4), (10.5, 10.8, 5), "iron"))
    return out


def shape(elements, **textures):
    return {"editor": {"allAngles": True}, "textureWidth": 16, "textureHeight": 16, "textures": textures, "elements": elements}


def write(path, what):
    path = HOME / path
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(what, indent=1) + "\n", "utf-8", newline="\n")


WOOD, IRON, ROPE = "game:block/wood/debarked/oak", "game:block/metal/ingot/iron", "game:block/cloth/reedrope"
STATES = [f"{kind}{by}" for kind in ("foot", "full") for by in range(4)] + ["head1", "head2", "head3", "barred"]
SOUNDS = {"place": "game:block/planks", "hit": "game:block/planks", "break": "game:block/planks", "walk": "game:walk/wood"}
NEVER = {"sidesolid": {"all": False}, "sideopaque": {"all": False}, "lightAbsorption": 0, "faceCullMode": "NeverCull", "rainPermeable": True, "materialDensity": 700}


def reach(state):
    by = int(state[-1]) / 4 if state[-1].isdigit() else 0
    return (by, 1) if state.startswith("foot") else (0, by) if state.startswith("head") else (0, 1)


def main():
    for state in STATES:
        elements = bars("foot", 0) if state == "barred" else bars(state[:-1], int(state[-1]))
        if state == "barred":
            elements += [box("bar", (0, 8.5, 9.5), (16, 11.5, 12), "bar"), box("holder", (7, 7.5, 9.5), (9, 12.5, 12.6), "iron")]
        write(f"shapes/block/gatebars/{state}.json", shape(elements, wood=WOOD, iron=IRON, bar="game:block/wood/debarked/pine"))
    for turn in range(4):
        write(f"shapes/block/gatewinch/{turn}.json", shape(winch(turn), wood=WOOD, iron=IRON, rope=ROPE))

    def boxes(state, turn):
        low, high = reach(state)
        return {"x1": 0, "y1": low, "z1": .4, "x2": 1, "y2": high, "z2": .75 if state == "barred" else .6, "rotateY": turn}
    turns = {"we": 0, "ns": 90}
    write("blocktypes/gatebars.json", {
        "code": "gatebars", "class": "kinandcraft.GateBars",
        "variantgroups": [{"code": "state", "states": STATES}, {"code": "side", "states": ["we", "ns"]}],
        "creativeinventory": {"general": ["*-full0-we"], "mechanics": ["*-full0-we"]},
        "shapebytype": {f"*-{state}-{side}": {"base": f"block/gatebars/{state}", "rotateY": turn} for state in STATES for side, turn in turns.items()},
        "blockmaterial": "Wood", "resistance": 6, **NEVER,
        "selectionboxbytype": {f"*-{state}-{side}": boxes(state, turn) for state in STATES for side, turn in turns.items()},
        "collisionboxbytype": {f"*-{state}-{side}": boxes(state, turn) for state in STATES for side, turn in turns.items()},
        "sounds": SOUNDS,
    })
    write("blocktypes/gatewinch.json", {
        "code": "gatewinch", "class": "kinandcraft.GateWinch", "entityClass": "kinandcraft.GateWinch",
        "entityBehaviors": [{"name": "MPConsumer", "properties": {"mechPartShape": None, "resistance": .005}}],
        "behaviors": [{"name": "HorizontalOrientable"}],
        "variantgroups": [{"code": "turn", "states": ["0", "1", "2", "3"]}, {"code": "side", "states": [*SIDES]}],
        "creativeinventory": {"general": ["*-0-north"], "mechanics": ["*-0-north"]},
        "shapebytype": {f"*-{turn}-{side}": {"base": f"block/gatewinch/{turn}", "rotateY": by} for turn in range(4) for side, by in SIDES.items()},
        "drops": [{"type": "block", "code": "kinandcraft:gatewinch-0-north"}],
        "blockmaterial": "Wood", "resistance": 3, **NEVER,
        "selectionbox": {"x1": .1, "y1": 0, "z1": .1, "x2": .9, "y2": .9, "z2": .9}, "collisionbox": {"x1": .1, "y1": 0, "z1": .1, "x2": .9, "y2": .8, "z2": .9},
        "combustibleProps": {"burnTemperature": 600, "burnDuration": 20}, "sounds": SOUNDS,
    })
    plank, nail = {"type": "item", "code": "game:plank-*"}, {"type": "item", "code": "game:metalnailsandstrips-*"}
    write("recipes/grid/drawgate.json", [
        {"ingredientPattern": "PNP,PPP,PNP", "width": 3, "height": 3, "ingredients": {"P": plank, "N": nail}, "output": {"type": "block", "code": "kinandcraft:gatebars-full0-we", "quantity": 4}},
        {"ingredientPattern": "RAR,PNP,PPP", "width": 3, "height": 3, "ingredients": {"P": plank, "N": nail, "R": {"type": "item", "code": "game:rope"}, "A": {"type": "block", "code": "game:woodenaxle-ud"}},
         "output": {"type": "block", "code": "kinandcraft:gatewinch-0-north"}},
    ])


if __name__ == "__main__":
    main()

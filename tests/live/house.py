"""Live trial: a builder puts up a whole house from a plan, with materials from a chest, and says what is missing.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/house.py run/local-01/engine
    python -B tests/live/house.py run/local-01/engine cancel    # only the house that is given up

The game is closed and opened again while the walls go up. At first there is no door in the chest. The house looks
south. A second house beside it is given up while the builder works on it.
"""
from collections import Counter
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import entity, hire, resident

THEA = "kinandcraft:resident-thea"
YARD, DOOR = (512060, 3, 512026), (512044, 3, 512030)
GIVEN = {"cobblestone-granite": 64, "slantedroofing-thatch-east-free": 60, "slantedroofingridge-thatch-ns-free": 10, "glass-plain": 3,
         "bed-wood-head-north": 1, "chest-east": 1, "door-solid-oak": 1, "planks-oak-ud": 20}
MADE_OF = {"wall": "cobblestone-granite", "window": "glass-plain", "roof": "slantedroofing-thatch-east-free",
           "ridge": "slantedroofingridge-thatch-ns-free", "door": "door-solid-oak", "bed": "bed-wood-head-north", "chest": "chest-east"}
SIDES = ["north", "east", "south", "west"]


def plan(turns=0):
    """Every part of the small house: where, what, and which way. The door looks south, and each turn takes it a quarter to the right."""
    drawn = json.loads((ROOT / "Villagers/assets/kinandcraft/config/villagerplans/small-house.json").read_text("utf-8"))
    deep, wide = len(drawn["levels"][0]), len(drawn["levels"][0][0])
    parts = [(x, y, z, *(drawn["signs"][sign] + " ").split(" ")[:2]) for y, level in enumerate(drawn["levels"])
             for z, row in enumerate(level) for x, sign in enumerate(row) if sign not in '."']
    for _ in range(turns):
        parts = [(deep - 1 - z, y, x, role, side and SIDES[(SIDES.index(side) + 1) % 4]) for x, y, z, role, side in parts]
        deep, wide = wide, deep
    door = next(p for p in parts if p[3] == "door")
    return [(DOOR[0] + x - door[0], DOOR[1] + y, DOOR[2] + z - door[2], role, side) for x, y, z, role, side in parts]


def flooring(turns=0):
    """Every cell of its floor, one block below the feet. Only for a door that looks south."""
    assert turns == 0, turns
    drawn = json.loads((ROOT / "Villagers/assets/kinandcraft/config/villagerplans/small-house.json").read_text("utf-8"))
    door = next((x, z) for z, row in enumerate(drawn["levels"][0]) for x, sign in enumerate(row) if drawn["signs"].get(sign, "").startswith("door"))
    return [(DOOR[0] + x - door[0], DOOR[1] - 1, DOOR[2] + z - door[1]) for z, row in enumerate(drawn["ground"]) for x, sign in enumerate(row) if sign == "="]


def code(role, side):
    return {"roof": f"slantedroofing-thatch-{side}-free", "bed": f"bed-wood-head-{side}", "chest": f"chest-{side}",
            "ridge": f"slantedroofingridge-thatch-{'ns' if side in ('north', 'south') else 'we'}-free"}.get(role, MADE_OF[role])


def block(s, x, y, z):
    return s.api(f"block?x={x}&y={y}&z={z}")["server"]


def standing(s, parts):
    return [p for p in parts if block(s, *p[:3])["block"] != "game:air"]


def count(s, parts):
    """How many blocks there are where the house goes. A door and a bed have two."""
    low, high = [min(p[n] for p in parts) for n in range(3)], [max(p[n] for p in parts) for n in range(3)]
    return int(s.command("testsite count:" + ",".join(map(str, low + high)), "Count").split()[1])


def goods(s):
    slots = block(s, *YARD)["inventory"]["slots"]
    return Counter({slot["code"].removeprefix("game:"): 0 for slot in slots if slot["count"]}) + \
        sum((Counter({slot["code"].removeprefix("game:"): slot["count"]}) for slot in slots if slot["count"]), Counter())


def view(s, name, x=8, z=9, up=6):
    s.aim((DOOR[0] + .5, DOOR[1] + 2.5, DOOR[2] - 3.5), (DOOR[0] + x, DOOR[1] + up, DOOR[2] + z))
    s.photo(name)


def follow(s, done, seconds, what):
    seen, stuck = [], []

    def ready():
        now = resident(s, THEA)[1]
        step = [now.get(k) for k in ("activity", "job", "result")]
        if not seen or seen[-1] != step:
            seen.append(step)
            print("  Thea:", step, flush=True)
        # Someone who was interrupted looks at what stands and goes on after a few seconds.
        stuck[:] = (stuck or [time.monotonic()]) if step[1] == "blocked" else []
        assert not stuck or time.monotonic() - stuck[0] < 45, (step, now.get("builderProblem"))
        return done(now)
    return wait(ready, seconds, what)


def give_up(s, parts, used):
    """The builder starts another house, and then nobody wants it any more."""
    if used:
        s.choose((DOOR[0] - 5, DOOR[1] - .45, DOOR[2] + 1), (DOOR[0] - 4.5, 3, DOOR[2] + 4.5), "villagepact house", "too close to the small house", refused=True)
    s.choose((DOOR[0] - 10, DOOR[1] - .45, DOOR[2]), (DOOR[0] - 9.5, 3, DOOR[2] + 3.5), "villagepact house", "The small house can stand here.")
    s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
    s.command("villagepact build", "Building the small house.")
    second = [(x - 10, *more) for x, *more in parts]
    follow(s, lambda now: count(s, second) >= 2, 120, "the first walls of another house")
    s.aim((DOOR[0] - 9.5, 4, DOOR[2] - 3), (DOOR[0] - 9.5, 3, DOOR[2] + 4.5))
    s.command("villagepact house cancel", "Nobody builds here any more.")
    wait(lambda: resident(s, THEA)[1].get("result") == "order returned", 120, "the builder to bring everything back")
    left = +(Counter(GIVEN) - used)
    # The walls are made of what there is most of.
    left[max(("cobblestone-granite", "planks-oak-ud"), key=left.__getitem__)] -= count(s, second)
    assert goods(s) == +left, (goods(s), left)
    print("PASS a house that nobody wants any more is left as it is, and the materials are back", flush=True)


def main(simulation, only=None):
    parts, report = plan(), {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "yard", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        if only:
            s.command("testsite door", "Added door")
            give_up(s, parts, Counter())
            s.healthy()
            s.stop()
            return
        ground = (DOOR[0], DOOR[1] - .45, DOOR[2])  # The top of the ground, not the middle of the block.
        s.choose((YARD[0] - 2, YARD[1] - .45, YARD[2]), (YARD[0] - .5, 3, YARD[2] + 3.5), "villagepact house", "is in the way", refused=True)
        print("PASS a house cannot stand where something else stands", flush=True)
        s.choose(ground, (DOOR[0] + .5, 3, DOOR[2] + 3.5), "villagepact house", "The small house can stand here.")
        view(s, "outline")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command(f"villagepact build {who[1]}", "Building the small house.")
        began = time.monotonic()
        follow(s, lambda now: count(s, parts) >= 20, 240, "the first walls")
        view(s, "walls")
        s.stop()
        s.play()
        put = count(s, parts)
        assert 20 <= put < 60, put
        follow(s, lambda now: count(s, parts) > put + 5, 120, "the builder to go on after reopening")
        print(f"PASS the builder went on with {put} parts in place after the game was closed", flush=True)
        follow(s, lambda now: count(s, parts) >= 80, 400, "the roof to begin")
        view(s, "roof")
        follow(s, lambda now: "still needs 1 solid door" in now.get("activity", ""), 400, "the builder to ask for a door")
        there = standing(s, parts)
        assert [p[3] for p in parts if p not in there] == ["door"], [p for p in parts if p not in there]
        print("PASS everything stands but the door, and the builder says so", flush=True)
        s.command("testsite door", "Added door")
        follow(s, lambda now: now.get("activity") == "Finished the small house", 120, "the house")
        report["seconds"] = time.monotonic() - began
        wrong = [(p, found) for p in parts if (found := block(s, *p[:3])["block"]) != "game:" + code(*p[3:])]
        assert not wrong, wrong[:5]
        floor = flooring()
        wrong = [(c, found) for c in floor if (found := block(s, *c)["block"]) != "game:planks-oak-ns"]
        assert not wrong, wrong[:5]
        used = Counter(MADE_OF[p[3]] for p in parts) + Counter({"planks-oak-ud": len(floor)})
        GIVEN["soil-medium-none"] = len(floor)  # What was dug out for it.
        assert goods(s) == +(Counter(GIVEN) - used), (goods(s), Counter(GIVEN) - used)
        print(f"PASS all {len(parts)} parts and {len(floor)} floor blocks are where they should be, and the chest has exactly the rest", flush=True)
        view(s, "house")
        view(s, "behind", -8, -14)
        bed = next(p for p in parts if p[3] == "bed")
        step = {"north": (0, 1), "south": (0, -1), "east": (-1, 0), "west": (1, 0)}[bed[4]]
        side = (1, 0) if step[0] == 0 else (0, 1)
        s.choose(bed[:3], (bed[0] + .5 + side[0] - step[0], 3, bed[2] + .5 + side[1] - step[1]), "villagepact bed", "Selected bed")
        s.photo("inside")
        chest = next(p for p in parts if p[3] == "chest")
        angle = int(s.command("testsite angle:" + ",".join(map(str, chest[:3])), "Angle").split()[1])
        assert angle % 360 == dict(south=0, east=90, north=180, west=270)[chest[4]], (angle, chest)
        print("PASS somebody can live there, and the chest opens into the room", flush=True)
        at = entity(s, THEA)
        assert not (abs(at["x"] - DOOR[0] - .5) < 3 and DOOR[2] - 5 < at["z"] < DOOR[2] + 1), at

        give_up(s, parts, used)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, parts=len(parts), **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3) or sys.argv[2:] not in ([], ["cancel"]):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, and cancel for the last part only.")
    try:
        main(Path(sys.argv[1]), *sys.argv[2:])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

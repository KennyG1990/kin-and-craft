"""Live trial: a player meddles with a building site where the builder has to stand on something (#225).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/meddle.py run/local-01/engine

A narrow shed has a chimney that nobody reaches from the ground. Flowers grow around it. After the order the player puts
a stone and a chest where the builder wanted to stand. Then another shed is given up while the builder stands on something.
"""
from collections import Counter
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import DOOR, THEA, YARD, block, follow, goods
from timber import beside, hire, resident

STONE, OTHER, MUSHROOM = "cobblestone-granite", "cobblestone-andesite", "mushroom-fieldmushroom-normal"


def parts(away=0):
    drawn = json.loads((ROOT / "tests/live/Site/assets/kinandcraft/config/villagerplans/tall-shed.json").read_text("utf-8"))
    door = next((x, z) for z, row in enumerate(drawn["levels"][0]) for x, sign in enumerate(row) if sign == "D")
    return {(DOOR[0] + away + x - door[0], DOOR[1] + y, DOOR[2] + z - door[1]) for y, level in enumerate(drawn["levels"])
            for z, row in enumerate(level) for x, sign in enumerate(row) if sign != "."}


def around(house, wide=6):
    """How many blocks there are on and around the place of a shed."""
    low, high = [min(p[n] for p in house) for n in range(3)], [max(p[n] for p in house) for n in range(3)]
    return [low[0] - wide, low[1], low[2] - wide, high[0] + wide, high[1] + 2, high[2] + wide]


def count(s, box):
    return int(s.command("testsite count:" + ",".join(map(str, box)), "Count").split()[1])


def put(s, at, code):
    s.command("testsite block:" + ",".join(map(str, at)) + "," + code, "Was ")


def steps(s):
    houses = json.loads(s.command("testsite steps", "Steps ").removeprefix("Steps "))
    return houses[0] if houses else None


def order(s, away=0):
    s.choose((DOOR[0] + away, DOOR[1] - .45, DOOR[2]), (DOOR[0] + away + .5, 3, DOOR[2] + 3.5), "villagepact house tall-shed", "can stand here")
    s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
    beside(s, THEA)  # Whoever has nothing to do goes for a walk, and only somebody close by takes an order.
    s.command("villagepact build", "Building the tall shed.")
    return steps(s)


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "chest", THEA, "builder stay", "Building")
        # Creative builders use free materials. This trial checks actual costs and refunds.
        s.command("gamemode survival", "Game mode Survival set.")
        s.command(f"testsite add:{STONE}:64,{STONE}:16,door-solid-oak:1,door-solid-oak:1", "Added ")
        given = goods(s)

        # Mushrooms close to the high part, so that the best places are taken. They are worth something and stay, wild mushrooms do not (#287).
        shed = parts()
        west, north = min(p[0] for p in shed), min(p[2] for p in shed)
        mushrooms = [(west - 1, 3, north), (west, 3, north - 1), (west - 1, 3, north - 1), (west - 1, 3, north + 1), (west + 1, 3, north - 1), (west - 2, 3, north)]
        for at in mushrooms:
            put(s, at, MUSHROOM)
        plan = order(s)
        places = [tuple(p) for p in plan["places"]]
        assert places and not set(places) & set(mushrooms) and not set(places) & shed, plan
        # The lowest place gets a stone that is not theirs, and another column a chest.
        low = sorted({p for p in places if p[1] == 3})
        mine = {low[0]: OTHER}
        if len(low) > 1:
            mine[low[-1]] = "chest-east"
        for at, code in mine.items():
            put(s, at, code)
        print("  they wanted to stand on", places, "and now there is", mine, flush=True)
        began, most = time.monotonic(), []

        def done(now):
            most.append(len((steps(s) or {"now": []})["now"]))
            return now.get("activity") == "Finished the tall shed"
        follow(s, done, 600, "the shed")
        report["seconds"] = time.monotonic() - began
        s.aim((west, 7, north), (west - 7, 8, north + 9))
        s.photo("shed")
        assert max(most) > 0, most
        for at, code in {**mine, **{f: MUSHROOM for f in mushrooms}}.items():
            assert block(s, *at)["block"] == "game:" + code, (at, code, block(s, *at)["block"])
        blocks = count(s, around(shed))
        assert blocks == len(shed) + len(mine) + len(mushrooms), (blocks, len(shed), mine, mushrooms)
        used = given - goods(s)
        assert used == Counter({STONE: len(shed) - 2, "door-solid-oak": 1}), used
        print(f"PASS the shed stands after {report['seconds']:.0f} seconds. They stood on up to {max(most)} blocks of their own, and what the player put there is still there", flush=True)

        # Nobody wants the next one any more while they stand on something.
        second, given = parts(-14), goods(s)
        order(s, -14)
        follow(s, lambda now: len(steps(s)["now"]) > 0, 400, "the builder to stand on something")
        s.aim((DOOR[0] - 13.5, 4, DOOR[2] - 1), (DOOR[0] - 13.5, 3, DOOR[2] + 5.5))
        said = s.command("villagepact house cancel", "Nobody builds here any more.")
        assert "Only what they stood on comes away." in said and steps(s)["quit"], (said, steps(s))
        s.photo("given-up")
        follow(s, lambda now: steps(s) is None and now.get("job") == "done", 240, "what they stood on to come away")
        stand = sum(block(s, *p)["block"] != "game:air" for p in second)
        blocks = count(s, around(second))
        assert blocks == stand, (blocks, stand)
        doors = block(s, DOOR[0] - 14, DOOR[1], DOOR[2])["block"].startswith("game:door")
        used = given - goods(s)
        assert used == +Counter({STONE: stand - 2 * doors, "door-solid-oak": int(doors)}), (used, stand, doors)
        print(f"PASS the second one was given up with {stand} blocks in place. What they stood on is back in the chest", flush=True)
        s.photo("cleared")
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

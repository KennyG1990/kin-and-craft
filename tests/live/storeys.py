"""Live trial: a builder puts up a house with rooms under the roof, from the library of modules (#225, #238).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/storeys.py run/local-01/engine

The drawing is one that the module checks wrote with --drawings. The walls have a stone foot and timber corners, stairs
lead up, and nobody reaches the roof without something to stand on. The chest is filled up while they work.
"""
from collections import Counter
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import DOOR, SIDES, THEA, YARD, block, goods
from rooms import cells, rooms as window, seen
from timber import hire, resident

PLAN = "attic-house"
MADE_OF = {"wall": "daub-tan-normal", "wall.base": "stonebricks-granite", "wall.corner": "debarkedlog-oak-ud", "wall.band": "planks-oak-ud",
           "wall.gable": "planks-oak-ud", "wall.upper": "daub-tan-normal", "window": "glass-plain", "floor": "planks-oak-ud", "woodfloor": "planks-oak-ud",
           "stonefloor": "stonebricks-granite", "chimney": "claybricks-good-fire", "roof": "slantedroofing-thatch-east-free",
           "ridge": "slantedroofingridge-thatch-ns-free", "stairs": "plankstairs-oak-up-north-free", "door": "door-solid-oak",
           "fence": "woodenfence-oak-ew-free", "bed": "bed-wood-head-north", "chest": "chest-east", "chair": "chair-aged", "table": "table-aged",
           "crate": "crate", "barrel": "barrel", "shelf": "shelf-normal-east", "vessel": "storagevessel-black-fired",
           "planter": "clayplanter-black-fired", "lamp": "oillamp-black-up"}
WALLS = ("stonebricks-granite", "debarkedlog-oak-ud", "daub-tan-normal", "planks-oak-ud")  # One of these is stood on.


def parts():
    drawn = json.loads((ROOT / f"tests/live/Site/assets/kinandcraft/config/villagerplans/{PLAN}.json").read_text("utf-8"))
    found = [(x, y, z, *(drawn["signs"][sign] + " ").split(" ")[:2]) for y, level in enumerate(drawn["levels"])
             for z, row in enumerate(level) for x, sign in enumerate(row) if sign not in '."']
    found += [(x, -1, z, "woodfloor" if sign == "=" else "stonefloor", "") for z, row in enumerate(drawn["ground"])
              for x, sign in enumerate(row) if sign in "=o"]
    door = next(p for p in found if p[3] == "door")
    assert door[4] == "south", door
    return [(DOOR[0] + x - door[0], DOOR[1] + y, DOOR[2] + z - door[2], kind, side) for x, y, z, kind, side in found]


def item(kind):
    return MADE_OF.get(kind) or MADE_OF[kind.split(".")[0]]


def main(simulation):
    house, report = parts(), {}
    needs = Counter(item(p[3]) for p in house if p[3] != "firepit") + Counter(drygrass=1, firewood=4)
    for code in WALLS:
        needs[code] += 8  # Something to stand on.
    late = {item(kind) for kind in ("bed", "chest", "chair", "table", "crate", "barrel", "shelf", "vessel", "planter", "lamp", "door")} | {"drygrass", "firewood"}
    stacks = sorted([(code, min(left, 64)) for code, count in needs.items() for left in range(count, 0, -64)], key=lambda s: s[0] in late)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "chest", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        waiting = [(code, count) if not code.startswith(("bed-", "door-")) else (code, 1) for code, count in stacks]
        waiting += [("bed-wood-head-north", 1)] * (needs["bed-wood-head-north"] - 1)
        given = Counter()

        def fill():
            """What is left to give goes into the empty places, what holds the house up first. Two places stay free
            for the earth that they dig out."""
            free = 14 - len([1 for slot in block(s, *YARD)["inventory"]["slots"] if slot["count"]])
            now, waiting[:] = waiting[:max(free, 0)], waiting[max(free, 0):]
            if not now:
                return
            added = s.command("testsite add:" + ",".join(f"{code}:{count}" for code, count in now), "Added ")
            assert len(added.split()) == len(now) + 1, (added, now)
            given.update({code: 0 for code, _ in now})
            for code, count in now:
                given[code] += count
        fill()
        s.choose((DOOR[0], DOOR[1] - .45, DOOR[2]), (DOOR[0] + .5, 3, DOOR[2] + 3.5), "villagepact house " + PLAN, "can stand here")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command("villagepact build", "Building the ")
        began = time.monotonic()

        def view(name):
            for n, (x, z) in enumerate(((13, 11), (-13, 9), (12, -24))):
                s.aim((DOOR[0] + .5, DOOR[1] + 3.5, DOOR[2] - 6), (DOOR[0] + x, DOOR[1] + 10, DOOR[2] + z))
                s.photo(f"{name}-{n}")

        steps, stuck, looks = [], [], [150, 420, 700, 1000, 1400, 1800]

        def ready():
            now, passed = resident(s, THEA)[1], time.monotonic() - began
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not steps or steps[-1] != step:
                steps.append(step)
                print(f"  {passed:5.0f} s  Thea: {step} {now.get('lacking') or ''}", flush=True)
            stuck[:] = (stuck or [time.monotonic()]) if step[1] == "blocked" else []
            assert not stuck or time.monotonic() - stuck[0] < 60, (step, now.get("builderProblem"))
            if waiting:
                fill()
            if looks and passed > looks[0]:
                view(f"after-{looks.pop(0)}")
            return (step[0] or "").startswith("Finished")
        wait(ready, 3000, "the house")
        report["seconds"] = time.monotonic() - began
        view("house")

        found = {p[:3]: block(s, *p[:3])["block"].removeprefix("game:") for p in house}
        report["blocks"] = dict(Counter(f"{p[3]}: {found[p[:3]]}" for p in house))
        (s.out / "blocks.json").write_text(json.dumps(report["blocks"], indent=2), "utf-8")
        made = {kind: MADE_OF[kind].rsplit("-ud", 1)[0] for kind in MADE_OF if kind.startswith("wall")}
        wrong = [(p, found[p[:3]]) for p in house if p[3] in made and not found[p[:3]].startswith(made[p[3]])]
        assert not wrong, wrong[:5]
        turned = [(p, found[p[:3]]) for p in house if p[3] in ("roof", "stairs", "bed") and f"-{p[4]}" not in found[p[:3]]]
        assert not turned, turned[:5]
        print(f"PASS all {len(house)} parts stand, with a stone foot, timber corners and boards in the gables", flush=True)

        # Nothing that they stood on is left. A door and a bed have two blocks.
        low, high = [min(p[n] for p in house) for n in range(3)], [max(p[n] for p in house) for n in range(3)]
        low[1] = DOOR[1]
        blocks = int(s.command("testsite count:" + ",".join(map(str, low + high)), "Count").split()[1])
        expected = sum(1 + (p[3] in ("door", "bed")) for p in house if p[1] >= DOOR[1])
        assert blocks == expected, (blocks, expected)
        used = given - goods(s)
        extra = {code: used[code] - count for code, count in Counter(item(p[3]) for p in house if p[3] != "firepit").items() if used[code] != count}
        assert not extra, extra
        print("PASS what they stood on is back in the chest", flush=True)

        def home():
            return [b for b in seen(s) if any(abs(c[0] - DOOR[0]) + abs(c[2] - DOOR[2]) < 6 for r in b["Rooms"] for c in cells(r))]
        window(s, "open")
        there, = wait(home, 60, "the village to see the house")
        window(s, "building", there["Id"])
        s.photo("plan")
        window(s, "close")
        (s.out / "home.json").write_text(json.dumps(there), "utf-8")
        report["rooms"] = [(r["Kinds"], r["Cover"], len(list(cells(r)))) for r in there["Rooms"]]
        print("  the village sees:", report["rooms"], "holes", there["Gaps"], flush=True)
        assert not there["Gaps"] and sum(t["What"] == "bed" for r in there["Rooms"] for t in r["Things"]) == 2, there
        for r in there["Rooms"]:
            spots = list(cells(r))
            middle = [sum(c[n] for c in spots) / len(spots) for n in (0, 2)]
            far = max(spots, key=lambda c: abs(c[0] - middle[0]) + abs(c[2] - middle[1]))
            s.aim((middle[0] + .5, far[1] + .8, middle[1] + .5), (far[0] + .5, far[1], far[2] + .5))
            s.photo("inside-" + str(r["Id"]))
        print(f"PASS the house stands after {report['seconds'] / 60:.0f} minutes, and the village sees closed rooms with two beds", flush=True)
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

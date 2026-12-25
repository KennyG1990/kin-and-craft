"""Live trial: what belongs to a camp is safe from strangers (#295).

    python -B tests/live/campland.py <folder with SocietySim.Cli.dll>

A world with one camp and two players without special rights. Neither can open or break anything of the camp, both can go
through its doors, and the ground around it is free. The builder of the camp goes on building. After a restart nothing has
changed, and with CampsAreSafe false the camp is open to everybody.
"""
import json
import math
from pathlib import Path
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, GUEST, ROOT, spot, wait

HOME, PORT = ROOT / "run/campland", 47840


def find(s, area, start):
    """Where the blocks are whose name starts like this."""
    return [tuple(int(n) for n in at.split(",")) for at in s.host(f"find {area} {start}")]


def main(engine):
    s, report = Wild(engine, HOME, PORT), {}
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.join(GUEST, (MIDDLE, 150, MIDDLE))
        for who in (FOUNDER, GUEST):
            s.host(f"mode {who} Survival")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        at, _ = wait(lambda: camps(s), 300, "a place", 5)[0]
        visit(s, at)
        visit(s, at, GUEST, 22)
        here = settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        # A ruin close by may have a chest too.
        owned = [o for o in (*find(s, area, "chest-"), *find(s, area, "bed-hay-head"), *find(s, area, "firepit")) if math.dist((o[0], o[2]), (x, z)) < 12]
        assert len(owned) == len(here) + 5, owned

        def may(what, build=True, who=(FOUNDER, GUEST)):
            return [s.host(f"may {w} {spot(what)}{' build' if build else ''}") for w in who]
        wait(lambda: not any(may(owned[0])), 20, "the camp to be protected")
        for thing in owned:
            assert may(thing) == may(thing, False) == [False, False], (thing, may(thing), may(thing, False))
        free = [(x + 30 * i, y, z + 30 * j) for i, j in ((1, 0), (0, 1), (-1, 0), (0, -1))]
        print(f"PASS nobody can open or break any of the {len(owned)} chests, beds and fires of the camp", flush=True)

        # A door in the camp, as they will have in their house.
        door = next((i, h, j) for i in range(x - 8, x + 9) for j in range(z - 8, z + 9)
                    if (h := y) and all(math.dist((i, j), (o[0], o[2])) > 2 for o in owned) and s.host(f"doorway {i},{h},{j}"))
        assert may(door, False) == [True, True] and may(door) == [False, False], (door, may(door, False), may(door))
        print("PASS both can go through a door there, and cannot break it", flush=True)

        # The builder goes on.
        before = s.host("tally " + area)
        def walls():  # What a person puts there. Plants grow and go, and the wood cutter fells trees.
            grows = ("tallgrass", "flower", "soil-", "fruiting", "berry", "leaves", "log-grown", "forestfloor", "loose", "fern", "mushroom")
            now = {k: v - before.get(k, 0) for k, v in s.host("tally " + area).items() if v > before.get(k, 0) and not k.startswith(grows)}
            return now if sum(now.values()) >= 25 else None
        s.do("time calendarspeedmul 0.5", "0.5")
        # A wolf once killed the wood cutter here. Danger has trials of its own.
        new = wait(lambda: s.host(f"calm {x},{z} 100") is not None and walls(), 600, "the builder to put up a wall", 5)
        wall = max(new, key=lambda k: new[k])
        stands = [p for p in find(s, area, wall)]
        assert stands and all(may(p) == [False, False] for p in stands), (wall, stands)
        print(f"PASS the builder goes on: {new}. Nobody can break any of the {len(stands)} blocks of {wall}", flush=True)
        # The tree grows a leaf while the wood cutter is on the way to it. They fell it all the same.
        def grown():
            for p in s.host("people"):
                if p["Now"]["activity"] == "Walking to the tree" and (got := s.host(f"branch {p['Id']}")):
                    return p, got
        cutter, leaf = wait(grown, 900, "somebody on the way to a tree", .5)
        wait(lambda: not s.host(f"find {leaf['At']} {leaf['At']} leaves"), 60, "the tree with one more leaf to be felled", 1)
        s.healthy()
        print(f"PASS {cutter['Name']} fells a tree of {leaf['Blocks']} blocks that has one more by now", flush=True)
        around = [may(p) for p in free]
        assert sum(m == [True, True] for m in around) >= 3, around  # The house may stand on one of these places.
        print("PASS the ground around is free", flush=True)
        claims = lambda: [c for c in s.host("claims") if not c.startswith(("Trader:", "custommessage-"))]  # The game claims the land of traders and treasure hunters itself.
        report.update(at=at, owned=owned, new=new, claims=claims())
        assert len(report["claims"]) == 1, report["claims"]

        s.healthy()
        s.stop()
        s.start()
        s.join(FOUNDER, (x + 20, y + 30, z))
        s.join(GUEST, (x + 22, y + 30, z))
        time.sleep(15)
        assert len(claims()) == 1, claims()
        assert all(may(p) == [False, False] for p in owned + stands)
        print("PASS after a restart it is the same, and still one claim", flush=True)
        s.healthy()
        s.stop()
        s.settings(CampsAreSafe=False)
        s.start()
        s.join(FOUNDER, (x + 20, y + 30, z))
        s.join(GUEST, (x + 22, y + 30, z))
        wait(lambda: not claims(), 60, "the claim to be gone")
        assert all(may(p) == may(p, False) == [True, True] for p in owned + stands)
        print("PASS with CampsAreSafe false everybody can use and break everything there", flush=True)
        s.healthy()
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

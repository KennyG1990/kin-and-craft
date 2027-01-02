"""Live trial: a builder on their own does something else while a player stands idle on the building site (#932).

    python -B tests/live/inmyway.py <folder with SocietySim.Cli.dll>

Everything for the walls and the roof of a cottage lies in the chest. The player stands where one of the wall blocks goes, and does not react. In the end
only that part is left. The builder says who is in the way, and soon does something else. Then the player steps aside, and the block has to come.
"""
from pathlib import Path
import sys
import time

from newcomers import World
from ownvillage import hiring
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/inmyway", 48292
GOODS = "cob-none:60 slantedroofing-thatch-east-free:40 slantedroofingridge-thatch-ns-free:10"
ELSE = "Cutting", "Gathering", "Picking", "Digging", "Making", "Getting", "Collecting"  # What a builder does who does not wait.


def main(engine):
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    try:
        s.start()
        uneven, (x, y, z) = s.meadow()
        print(f"A meadow at {x}, {y}, {z}, {uneven:.1f} blocks uneven", flush=True)
        ground = lambda i, j: s.host(f"lay {i},{j} 0 1")[0][0] + 1  # noqa: E731
        s.join(FOUNDER, (x, y, z), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        s.host("rain 0")
        s.do("villagepact found Dale", "Founded Dale.")
        s.do("villagepact newcomer off", "Nobody new comes to Dale.")
        chest = x - 3, ground(x - 3, z - 8), z - 8
        s.host(f"set game:chest-south {spot(chest)} {spot(chest)}")
        s.host(f"fill {spot(chest)} {GOODS}")
        thea = hiring(s, x, z, ground)("thea", "builder", (x, ground(x, z + 6), z + 6))
        s.host(f"move {FOUNDER} {x + 12},{ground(x + 12, z + 12) + 1},{z + 12}", 60)
        began, last = time.monotonic(), None
        clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731

        def now():
            nonlocal last
            s.healthy()
            p, = [p for p in s.host("people") if p["Id"] == thea]
            does = " ".join({p["Now"]["activity"] or "": 0, p["Now"]["lacking"] or "": 0}).strip()
            if does != last:
                last = does
                print(f"  {clock():>6}  {does} {p['Pack'] or ''}", flush=True)
            return does

        def until(done, seconds, what):
            try:
                return wait(done, seconds, what, 1)
            except TimeoutError:
                raise AssertionError(f"FAIL after {clock()} there is still no {what}. The builder: {last}. The house: {s.host('works parts')}")

        def walls():
            now()
            parts = [p.split() for h in s.host("works parts") if h["Plan"] == "home" for p in h["Parts"]]
            feet = [tuple(map(int, at.split(","))) for role, at in parts if role == "wall"]
            return feet and [c for c in feet if c[1] == min(f[1] for f in feet)]
        low = until(walls, 180, "plan for a house")
        mine = low[len(low) // 2]
        s.host(f"move {FOUNDER} {spot(mine)}", 60)
        print(f"PASS after {clock()} they plan a cottage, and the player stands at {spot(mine)}, where one of its {len(low)} lowest wall blocks goes", flush=True)
        until(lambda: f"{FOUNDER} stands where the next " in now(), 420, "word about the player in the way")
        blocked = time.monotonic()
        assert not s.host(f"cells {spot(mine)} {spot(mine)} cob"), "The block stands already, so nobody was in the way"
        print(f"PASS after {clock()} the builder says who is in the way: {last}", flush=True)
        until(lambda: now().startswith(ELSE), 180, "other work")
        print(f"PASS {time.monotonic() - blocked:.0f} s later the builder does something else: {last}", flush=True)
        s.host(f"move {FOUNDER} {x + 12},{ground(x + 12, z + 12) + 1},{z + 12}", 60)
        aside = time.monotonic()
        until(lambda: now() and s.host(f"cells {spot(mine)} {spot(mine)} cob"), 480, "wall block where the player stood")
        print(f"PASS {time.monotonic() - aside:.0f} s after the player has stepped aside the block stands", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

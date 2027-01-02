"""Live trial: a wood cutter fells trees on a slope, where no ground beside the trunk is level with it (#910).

    python -B tests/live/slopetree.py <folder with SocietySim.Cli.dll>

Three small trees stand on the land of a village: one a step higher than the ground around it, one two steps higher, and one a step lower. No other tree is left close by.
The wood cutter is the first one in the village, and the chest with the axe stands nearer to the middle than the empty one, so it is also the one that all of them would use (#943). Nobody gives an order. All three have to be felled, and the timber has to get home. It ends as soon as it is there.
"""
from pathlib import Path
import sys
import time

from newcomers import World
from ownvillage import hiring
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/slopetree", 48296
LOGS, SOIL = 5, "soil-medium-none"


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
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        s.host("rain 0")
        s.do("villagepact found Dale", "Founded Dale.")
        s.do("villagepact newcomer off", "Nobody new comes to Dale.")
        s.host(f"fell {x - 100},{y - 30},{z - 100} {x + 100},{y + 60},{z + 100}", 120)
        stems = {}
        for n, (what, up) in enumerate((("one step up", 1), ("two steps up", 2), ("one step down", -1))):
            i, j = x + 9 + 6 * n, z - 6
            h = ground(i, j)  # Where somebody stands there. The land around the tree is level with that.
            s.host(f"set air {i - 2},{h},{j - 2} {i + 2},{h + 9},{j + 2}")
            s.host(f"set {SOIL} {i - 2},{h - 3},{j - 2} {i + 2},{h - 1},{j + 2}")
            foot = h + up
            if up > 0:
                s.host(f"set {SOIL} {i},{h},{j} {i},{foot - 1},{j}")
            s.host(f"set log-grown-oak-ud {i},{foot},{j} {i},{foot + LOGS - 1},{j}")
            s.host(f"set leaves-grown1-oak {i - 1},{foot + LOGS},{j - 1} {i + 1},{foot + LOGS},{j + 1}")
            stems[what] = i, foot, j
        store = x - 6, z - 8
        for n, goods in enumerate(("", "axe-felling-copper:1")):
            at = store[0] + 3 * n, ground(store[0] + 3 * n, store[1]), store[1]
            s.host(f"set game:chest-south {spot(at)} {spot(at)}")
            if goods:
                s.host(f"fill {spot(at)} {goods}")
        ivo = hiring(s, x, z, ground)("ivo", "arborist", (x, ground(x, z + 6), z + 6))
        began, last, down = time.monotonic(), None, {}
        clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731
        wood = lambda i, h, j: len(s.host(f"cells {i},{h},{j} {i},{h + LOGS - 1},{j} log-grown"))  # noqa: E731
        assert all(wood(*c) == LOGS for c in stems.values()), f"FAIL The trees do not stand as they should: {[(k, wood(*c)) for k, c in stems.items()]}"

        def look():
            nonlocal last
            s.healthy()
            p, = [p for p in s.host("people") if p["Id"] == ivo]
            does = " ".join({p["Now"]["activity"] or "": 0, p["Now"]["lacking"] or "": 0}).strip()
            if does != last:
                last = does
                print(f"  {clock():>6}  {does} {p['Pack'] or ''}", flush=True)
            for what, c in stems.items():
                if what not in down and wood(*c) == 0:
                    down[what] = time.monotonic() - began
                    print(f"PASS after {clock()} the tree {what} is felled, from {int(p['Y']) - c[1]:+d} beside its lowest block", flush=True)
            return len(down) == len(stems)
        try:
            wait(look, 600, "all three trees", 1)
        except TimeoutError:
            raise AssertionError(f"FAIL after {clock()} these trees still stand: {[w for w in stems if w not in down]}. The wood cutter: {last}")
        home = lambda: look() and sum(n for c in s.host(f"find {x - 48},{y - 12},{z - 48} {x + 48},{y + 16},{z + 48} chest-") for k, n in s.host(f"chest {c}").items() if "log-placed-" in k)  # noqa: E731
        logs = wait(lambda: (n := home()) >= 2 * LOGS and n, 180, "the timber in a chest", 2)
        print(f"PASS after {clock()} {logs} logs lie in a chest", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

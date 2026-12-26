"""Live trial: somebody closes the way in front of a villager, and only a gate is left (#515).

    python -B tests/live/gap.py <folder with SocietySim.Cli.dll> [<times>]

A wood cutter works in a village. While they walk over open ground a wall comes up all around them, with one gate in it, behind
them. They get stuck at the wall, look for another way, open the gate and go on with their work. That happens a few times.
"""
import math
from pathlib import Path
import re
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT, HALF = ROOT / "run/gap", 48010, 6
WALL, GATE = "game:cobblestone-granite", "game:roughhewnfencegate-oak-{}-closed-free"


def main(engine, times="3"):
    s, took = Server(engine, HOME, PORT), []
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("peace")
        s.host("rain 0")
        for n in range(9):  # Some trees, with open ground before them.
            x, z = 512030 - n // 3 * 5, 512012 + n % 3 * 5
            s.host(f"set game:soil-medium-none {x - 1},2,{z - 1} {x + 1},2,{z + 1}")
            s.host(f"set game:leaves-grown1-pine {x - 1},5,{z - 1} {x + 1},7,{z + 1}")
            s.host(f"set game:log-grown-pine-ud {x},3,{z} {x},6,{z}")
        who = load.hire(s, "arborist", (512060, 3, 512021))
        s.host(f"mode {FOUNDER} Spectator")
        s.host(f"move {FOUNDER} 512050,30,512040")
        s.do("villagepact keep 9", "The village keeps")

        def where():
            p = next(p for p in s.host("people") if p["Id"] == who)
            return p["X"], p["Z"], p["Now"]["activity"] or ""

        def around(x, z):
            return x - HALF, z - HALF, x + HALF, z + HALF

        def shut():
            """The wall, as soon as they walk over free ground. Returns its middle, or nothing."""
            x0, z0, _ = where()
            time.sleep(.3)
            x1, z1, doing = where()
            if not doing.startswith("Walking to") or math.dist((x0, z0), (x1, z1)) < .5:
                return None
            x, z = math.floor(x1 + x1 - x0), math.floor(z1 + z1 - z0)  # Setting up the wall takes about a second, and they walk on.
            a, b, c, d = around(x, z)
            # Nothing may stand there, and the next place where they go has to be outside.
            if any(not re.match("(game:)?(tallgrass|air)", k) for k in s.host(f"tally {a - 1},3,{b - 1} {c + 1},5,{d + 1}")):
                return None
            for low, high in (((a, b), (c, b)), ((a, d), (c, d)), ((a, b), (a, d)), ((c, b), (c, d))):
                s.host(f"set {WALL} {low[0]},3,{low[1]} {high[0]},4,{high[1]}")
            # The gate is on the side that they come from.
            if abs(x1 - x0) > abs(z1 - z0):
                at, side = (a if x1 > x0 else c, z), "w"
            else:
                at, side = (x, b if z1 > z0 else d), "n"
            s.host(f"set game:air {at[0]},3,{at[1]} {at[0]},4,{at[1]}")
            s.host(f"set {GATE.format(side)} {at[0]},3,{at[1]} {at[0]},3,{at[1]}")
            x2, z2, _ = where()
            if a < x2 < c + 1 and b < z2 < d + 1 and min(x2 - a - 1, z2 - b - 1, c - x2, d - z2) > .2:
                return x, z
            s.host(f"set game:air {a},3,{b} {c},4,{d}")
            return None

        for n in range(int(times)):
            s.do("time set 9", "time set")
            x, z = wait(shut, 600, "the wood cutter to walk over free ground", .1)
            a, b, c, d = around(x, z)
            began, last, out = time.monotonic(), "", None
            while time.monotonic() - began < 90 and out is None:
                px, pz, doing = where()
                if doing != last:
                    print(f"  {time.monotonic() - began:4.0f} s  {px - x:5.1f}, {pz - z:5.1f} from the middle: {doing}", flush=True)
                    last = doing
                if not (a - .5 < px < c + 1.5 and b - .5 < pz < d + 1.5):
                    out = time.monotonic() - began
                time.sleep(.3)
            looks = len(re.findall("Village clear approach", s.text()))
            print(f"  Round {n + 1}: {f'out after {out:.0f} s' if out else 'still inside after 90 s'}. They looked for a way {looks} times so far.", flush=True)
            took.append(out)
            s.host(f"set game:air {a},3,{b} {c},4,{d}")
        assert all(t and t < 40 for t in took), took
        assert looks < 12 * len(took), looks
        print(f"PASS each time they looked for the gate and were out after {[round(t) for t in took]} seconds", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:3])

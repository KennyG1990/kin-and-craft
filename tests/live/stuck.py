"""Live trial: a villager gets out of a pit, out of water, and down from where nobody can walk (#294).

    python -B tests/live/stuck.py <folder with SocietySim.Cli.dll> [<seconds for each>]
"""
from math import dist
from pathlib import Path
import sys
import time

from load import hire
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/stuck", 47842
SOIL = "game:soil-medium-none"
# Where they are put, and what is made there first: block, from, to.
PLACES = {
    "a pit three deep": ((512074, 3, 512040), [(SOIL, (512071, 3, 512037), (512077, 5, 512043)), ("game:air", (512074, 3, 512040), (512074, 5, 512040))]),
    "a wide pit": ((512074, 3, 512056), [(SOIL, (512069, 3, 512051), (512079, 5, 512061)), ("game:air", (512072, 3, 512054), (512076, 5, 512058))]),
    "a pond": ((512094, 2, 512040), [("game:water-still-7", (512091, 1, 512037), (512097, 2, 512043))]),
    "a pillar four high": ((512094, 7, 512056), [("game:cobblestone-granite", (512094, 3, 512056), (512094, 6, 512056))]),
}


def main(engine, seconds="80"):
    s, bad = Server(engine, HOME, PORT), []
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("peace")
        s.host("rain 0")
        who = hire(s, "cook", (512060, 3, 512021))
        s.host(f"move {FOUNDER} 512084,3,512048")

        def land():
            """How much there is of everything. Grass grows on the earth meanwhile."""
            all = {}
            for code, count in s.host("tally 512060,1,512030 512104,9,512066").items():
                code = "soil" if code.startswith("soil-") else code
                if not code.startswith("tallgrass"):
                    all[code] = all.get(code, 0) + count
            return all
        now = lambda: next(p for p in s.host("people") if p["Id"] == who)
        for what, (at, blocks) in PLACES.items():
            for code, low, high in blocks:
                s.host(f"set {code} {','.join(map(str, low))} {','.join(map(str, high))}")
            before = land()
            s.do("time set 9", "time set")
            s.host(f"bring {who} {at[0]},{at[1]},{at[2]}")
            began, last, out = time.monotonic(), "", None
            while time.monotonic() - began < float(seconds) and out is None:
                p = now()
                here = f"{p['X']:.1f},{p['Y']:.1f},{p['Z']:.1f} {p['Now']['activity']}"
                if here != last:
                    print(f"  {time.monotonic() - began:4.0f} s  {here}", flush=True)
                    last = here
                if dist((p["X"], p["Z"]), (at[0] + .5, at[2] + .5)) > 7 and abs(p["Y"] - 3) < .6:
                    out = time.monotonic() - began
                time.sleep(1)
            left = {k: (before.get(k, 0), v) for k, v in land().items() if before.get(k, 0) != v}
            print(f"{'PASS' if out else 'STUCK'} {what}: {f'out after {out:.0f} s' if out else 'still there'}. Changed: {left}", flush=True)
            if not out or left:
                bad.append(what)
            s.host(f"bring {who} 512050,3,512012")
            s.healthy()
        assert not bad, bad
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

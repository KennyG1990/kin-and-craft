"""Live trial: people of a camp take what has rotted out of their chests and pockets, and throw it away outside (#503).

    python -B tests/live/rot.py <folder with SocietySim.Cli.dll> <saved world>

The saved world is that of a camp with a house. One chest is full, and most of it is rot. Somebody has some in a pocket, and a chest
that belongs to nobody in the camp has some, too. Nobody is told anything.
"""
import math
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
import re

HOME, PORT = ROOT / "run/rot", 47992


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 1", "1")
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        chests = s.host(f"find {area} chest-")
        # Every place that is still free in one of the chests that they work from.
        for full in sorted(chests, key=lambda c: -len(s.host(f"chest {c}"))):
            s.host(f"stuff {full} 0 rot:64")
            if s.host(f"chest {full}").get("rot", 0) >= 256:
                break
        # One that a player put down at the edge of the camp.
        hx, hz = x + 11, z + 11
        ground = max(int(c.split(",")[1]) for c in s.host(f"find {hx},{y - 12},{hz} {hx},{y + 12},{hz} soil-|gravel-|sand-|rock-") or [f"{hx},{y - 1},{hz}"])
        theirs = f"{hx},{ground + 1},{hz}"
        s.host(f"set game:chest-east {theirs} {theirs}")
        s.host(f"fill {theirs} rot:5")
        one = next(p for p in near(s, at) if p["Now"]["trade"] and not p["Pack"])
        s.host(f"pack {one['Id']} rot:3")
        before = {c: s.host(f"chest {c}").get("rot", 0) for c in chests}
        print(f"Rot in {full}: {before[full]}. {one['Name']} has 3 in a pocket.", flush=True)
        assert before[full] >= 256, before
        goods = lambda: sum(n for c in chests for k, n in s.host(f"chest {c}").items() if k != "rot") + sum(  # noqa: E731
            n for p in near(s, at, 200) for k, n in (p["Pack"] or {}).items() if k != "rot")
        steps, where = {}, []

        def clean():
            for p in near(s, at, 200):
                now = p["Now"]["activity"]
                if steps.get(p["Name"]) != now:
                    steps[p["Name"]] = now
                    if "rotted" in (now or ""):
                        print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                if "Throwing" in (now or ""):
                    where.append((p["Name"], round(math.hypot(p["X"] - x, p["Z"] - z))))
            s.healthy()
            return not any(s.host(f"chest {c}").get("rot", 0) for c in chests) and not any("rot" in (p["Pack"] or {}) for p in near(s, at, 200))
        began = time.monotonic()
        wait(clean, 900, "all of the rot to be gone", 1)
        took = time.monotonic() - began
        lies = s.host(f"fallen {area}")
        assert lies.get("rot", 0) > 0 or took > 500, lies  # What lies on the ground is gone after ten minutes.
        close = s.host(f"fallen {x - 11},{y - 24},{z - 11} {x + 11},{y + 24},{z + 11}")
        assert not close.get("rot"), f"In the middle of the camp: {close}"
        print(f"PASS after {took:.0f} s no chest and no pocket has any rot. It lies outside: {lies.get('rot')}. How far from the fire they were: {sorted(set(where))}", flush=True)
        assert s.host(f"chest {theirs}") == {"rot": 5}, s.host(f"chest {theirs}")
        print("PASS nobody touched the chest that is not theirs", flush=True)
        wait(lambda: any(p["Now"]["job"] and "rotted" not in (p["Now"]["activity"] or "") for p in near(s, at, 200)), 120, "somebody to work", 1)
        print("PASS they go on with their work", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())

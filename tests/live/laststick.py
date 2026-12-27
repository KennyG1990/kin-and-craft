"""#659: a camp with plenty of logs waits for sticks, and none lie around any more.

    python -B tests/live/laststick.py <engine folder> <saved world> [minutes]

The trial takes all sticks but one out of the chests, and picks up those on the ground. Many logs lie there, so nobody needs wood. The wood cutter has to fell a tree for its sticks, and the fence that
the builder waits for gets done. Then no more trees fall for sticks.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/laststick", 48178


def main(engine, saved, minutes=30):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")  # It stays day.
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        low, high = f"{x - 48},{y - 24},{z - 48}", f"{x + 48},{y + 24},{z + 48}"
        fences = lambda: sum(n for k, n in s.host(f"tally {low} {high}").items() if k.startswith("roughhewnfence-"))  # noqa: E731
        chests = lambda what: sum(n for k, n in s.host(f"chests {low} {high}").items() if k.startswith(what))  # noqa: E731

        def bare():
            """No sticks on the ground."""
            for part in range(x - 48, x + 48, 24):
                for c in s.host(f"cells {part},{y - 20},{z - 48} {part + 23},{y + 20},{z + 48} loosestick"):
                    s.host(f"set air {c} {c}")
        bare()
        for c in s.host(f"find {low} {high} chest-"):  # Not what lies in the vessels of a ruin.
            s.host(f"take {c} stick")
        had, logs = fences(), chests("log-placed-")
        assert logs >= 24, f"There are only {logs} logs, so they fell a tree anyway."
        print(f"{logs} logs, {chests('stick')} sticks, {had} fences", flush=True)
        began, told, trees = time.monotonic(), {}, []

        def look():
            s.healthy()
            s.host(f"calm {x},{z} 100")
            for p in near(s, at):
                does = p["Now"]["activity"] or ""
                if told.get(p["Name"]) != does:
                    if re.search(r"stick|fence|[Ff]elling|still needs", does):
                        print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {does[:140]} {p['Pack'] or ''}", flush=True)
                    if does.startswith("Felling"):
                        trees.append(p["Name"])
                told[p["Name"]] = does
            return True
        look()
        wait(lambda: look() and any("fence" in (d or "") for d in told.values()), 300, "somebody to wait for a fence", 2)
        wait(lambda: look() and trees, minutes * 60, "somebody to fell a tree", 2)
        print(f"PASS after {time.monotonic() - began:.0f} s {trees[0]} fells a tree, although {chests('log-placed-')} logs lie there", flush=True)
        wait(lambda: look() and fences() >= had + 8, minutes * 60, "the next fences to stand", 3)
        print(f"PASS after {time.monotonic() - began:.0f} s {fences() - had} more fences stand, after {len(trees)} trees", flush=True)
        wait(lambda: look() and not any("fence" in (d or "") for d in told.values()), minutes * 60, "nobody to wait for a fence any more", 3)
        count, end = len(trees), time.monotonic() + 240
        print(f"  {time.monotonic() - began:5.0f} s  nobody waits for a fence any more. {chests('stick')} sticks, {count} trees", flush=True)
        while time.monotonic() < end:
            look()
            time.sleep(2)
        assert len(trees) - count <= 1, f"They go on felling: {len(trees)} trees, {count} for the fence"
        print(f"PASS in the four minutes after that {len(trees) - count} trees fall", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(int(a) for a in sys.argv[3:]))

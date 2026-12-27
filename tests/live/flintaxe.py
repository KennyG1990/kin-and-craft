"""Live trial: a camp whose only axe is worn out makes one of flint, and fells trees with it (#640).

    python -B tests/live/flintaxe.py <folder with SocietySim.Cli.dll> <saved world> [minutes]

The saved world has a camp with a wood cutter that waits for wood. Their axe has three uses left. A few flints and sticks lie in a chest,
as they pick them up themselves. Nobody gets an order. An axe of flint lasts for 60 logs, so in the end they throw that one away and make the next.
Then every axe is gone, as after the death of somebody who carried it, and the tool chest is full. The new one waits in a store until there is room.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/flintaxe", 48146


def main(engine, saved, minutes=60):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 30},{z + 48}"
        chests = lambda: {c: s.host(f"chest {c}") for c in s.host(f"find {area} chest-")}  # noqa: E731

        def goods(kind):
            """In chests and in packs."""
            return sum(n for c in chests().values() for k, n in c.items() if k.startswith(kind)) + \
                sum(n for p in near(s, at, 200) for k, n in (p["Pack"] or {}).items() if k.startswith(kind))
        for chest, holds in chests().items():
            for kind in ("axe-felling-copper", "axe-flint"):
                if kind in holds:
                    s.host(f"take {chest} {kind}")
        tools = next(c for c, holds in chests().items() if any(k.startswith("saw-") for k in holds))
        s.host(f"fill {tools} axe-felling-copper:1:3")
        room = max(chests(), key=lambda c: 16 - len(s.host(f"chest {c}")))
        s.host(f"fill {room} flint:4 stick:8")
        print(f"  The axe at {tools} has three uses left. Flint and sticks lie at {room}. Logs: {goods('log-placed-')}", flush=True)
        began, told, used = time.monotonic(), {}, []

        def look():
            for p in near(s, at, 200):
                now = p["Now"]["activity"] or ""
                if "axe-flint" in (p["Pack"] or {}) and re.search("to the tree|Felling|felled timber", now):
                    used.append(now)  # The blows themselves take only a few seconds.
                if told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    if re.search("axe|flint|tree|timber", now, re.I):
                        print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            s.healthy()
            return told

        wait(lambda: look() and goods("axe-flint"), 900, "somebody to make an axe of flint", 1.5)
        print(f"PASS after {time.monotonic() - began:.0f} s they have made an axe of flint, and nobody told them to", flush=True)
        had = goods("log-placed-")
        wait(lambda: "Felling" in str(look().values()), 900, "the wood cutter to fell a tree", 1)
        wait(lambda: look() and goods("log-placed-") >= had + 5, 600, "the timber", 1.5)
        print(f"PASS after {time.monotonic() - began:.0f} s they have felled a tree with it: {had} logs before, {goods('log-placed-')} now", flush=True)
        away = wait(lambda: any("Throwing away a worn-out axe" in a for a in look().values()), minutes * 60, "the axe to be worn out", 1)
        assert away is not False
        print(f"PASS after {time.monotonic() - began:.0f} s it is worn out, and somebody throws it away", flush=True)
        for chest in chests():
            s.host(f"take {chest} log-")  # With enough of them nobody goes for a tree.
        used.clear()
        wait(lambda: look() and used, 1200, "the next axe to be used", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s they fell trees with the next one. The axe of copper still lies there: {goods('axe-felling-copper')}", flush=True)
        wait(lambda: look() and not any("axe" in k for p in near(s, at, 200) for k in (p["Pack"] or {})), 600, "everybody to put their axe away", 1)
        for chest in chests():
            s.host(f"take {chest} axe-")
        full = 0
        try:
            while full < 40:
                s.host(f"fill {tools} gear-rusty:1")
                full += 1
        except (AssertionError, RuntimeError):
            pass  # No room any more.
        assert 0 < full < 40 and not goods("axe-"), full
        s.host(f"fill {room} flint:4 stick:8")
        print(f"  Every axe is gone, and {full} other things fill the tool chest", flush=True)
        wait(lambda: look() and goods("axe-flint"), 900, "the next axe", 1.5)
        lies = wait(lambda: look() and [c for c, holds in chests().items() if "axe-flint" in holds], 300, "the axe to lie in a store", 1.5)
        assert lies != [tools], lies
        print(f"PASS after {time.monotonic() - began:.0f} s a new axe lies at {lies}, because the tool chest is full", flush=True)
        s.host(f"take {tools} gear-rusty")
        for chest in chests():
            s.host(f"take {chest} log-")
        used.clear()
        wait(lambda: look() and used, 1200, "somebody to fetch it and go for a tree", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s they have fetched it and use it", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(int(a) for a in sys.argv[3:4]))

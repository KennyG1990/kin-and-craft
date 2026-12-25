"""Live trial: a camp whose chests are full builds a store and puts things in order (#355).

    python -B tests/live/store.py <folder with SocietySim.Cli.dll> <saved world>

The saved world has a camp whose first house and kiln shelter stand. The trial fills their chests, and nobody gives an order.
Red clay is of no use to anybody there, so it has to end up in the store.
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/store", 47868
JUNK = "clay-red"


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.do("time set 7", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        chests = lambda: s.host(f"find {area} chest-")
        inside = lambda c: s.host("chest " + c)
        old = set(chests())
        first = [c for c in old if c in s.host(f"find {area} chest-south")]
        used = {c: inside(c) for c in first}
        trunk = next(c for c in first if "packeddirt" in used[c] or "chest-east" in used[c])  # The one of the builder.
        print("In their first chests:", used, flush=True)
        # Enough for the store lies there, and then there is no room. The tools stay as they are.
        for c in (c for c in first if not any("copper" in k for k in used[c])):
            full = sum(-(-n // 64) for n in used[c].values())
            goods = [f"{JUNK}:64"] * 2 + ["log-placed-oak-ud:16"] * 5 + ["drygrass:64"] * 7 if full < 2 else [f"{JUNK}:64"] * max(0, 13 - full)
            s.host(f"fill {c} " + " ".join(goods))
        clay = s.host("chests " + area).get(JUNK, 0)
        assert clay, "The trial put no red clay there."
        began, told = time.time(), {}

        def look(done):
            s.host(f"calm {x},{z} 100")
            for p in near(s, at):
                now = [p["Now"][k] for k in ("activity", "job", "lacking")]
                if told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            s.healthy()
            return done()
        wait(lambda: look(lambda: "wants a store" in s.text()), 240, "them to want a store", 2)
        print(f"PASS after {time.time() - began:.0f} s they want a store", flush=True)
        new = wait(lambda: look(lambda: found if len(found := set(chests()) - old) == 4 and re.search("Finished the store", str(told)) else None), 2400, "a store with four chests", 2)
        print(f"PASS after {(time.time() - began) / 60:.0f} minutes it stands, with chests at {sorted(new)}", flush=True)

        # Now it is full again. What no house needs goes over to the new chests.
        free = 16 - sum(-(-n // (16 if "log" in k else 64)) for k, n in inside(trunk).items())
        if free > 3:
            s.host(f"fill {trunk} " + " ".join([f"{JUNK}:64"] * (free - 3)))
        clay = s.host("chests " + area).get(JUNK, 0)

        def carried_over():
            goods = {c: inside(c) for c in new}
            return goods if any(JUNK in g for g in goods.values()) else None
        goods = wait(lambda: look(carried_over), 900, "red clay in the store", 3)
        print(f"PASS after {(time.time() - began) / 60:.0f} minutes somebody carried over what no house needs: {goods}", flush=True)
        carried = lambda: sum((p["Pack"] or {}).get(JUNK, 0) for p in near(s, at))
        left = wait(lambda: look(lambda: n if (n := s.host("chests " + area).get(JUNK, 0) + carried()) >= clay else None), 60, "all of the clay to be there", 3)
        print(f"PASS nothing got lost: {clay} red clay before, {left} now", flush=True)
        (HOME / "report.json").write_text(json.dumps(dict(at=at, chests=sorted(new), goods=goods)), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

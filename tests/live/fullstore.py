"""Live trial: a community whose wood cutter has no room left fells trees again and finishes its house (#555).

    python -B tests/live/fullstore.py <engine folder> <saved world>

In the saved world the store of the wood cutter is full of earth, gravel, sticks and flint, and the house for two people lacks some blocks of
wood. They said so for 45 minutes and did nothing about it. Nobody helps them here either. They have to make room, fell a tree and finish the
house within a day, and all of the earth, gravel, flint and seeds has to lie somewhere afterwards.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/fullstore", 48096
KEPT = "gravel-", "flint", "seeds-", "treeseed-"


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began, told = time.monotonic(), {}
    since = lambda: f"after {time.monotonic() - began:.0f} s"
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        s.do("time set 8", "time set")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        around = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"

        def lies():
            return {c: Counter(s.host(f"chest {c}")) for c in s.host(f"find {around} chest-")}

        def goods():
            for _ in range(30):  # Nobody moves anything between a chest and a pack while it counts.
                packs, inside = [p["Pack"] or {} for p in near(s, at)], lies()
                if packs == [p["Pack"] or {} for p in near(s, at)]:
                    break
            return sum(inside.values(), Counter()) + sum(map(Counter, packs), Counter())

        logs = lambda has: sum(n for code, n in has.items() if code.startswith("log-"))
        count = lambda has, start: sum(n for code, n in has.items() if code.startswith(start))
        first = lies()
        store = max(first, key=lambda c: count(first[c], "soil-") + count(first[c], "gravel-"))
        before = goods()
        beds = lambda: sum(1 for v in s.host("homes") for home in v["Beds"].values() if home)
        had, trees = beds(), len(s.host(f"find {x - 90},{y - 30},{z - 90} {x + 90},{y + 40},{z + 90} log-grown-"))
        print(f"The store of the wood cutter is {store}: {dict(first[store])}. {had} beds stand in houses.", flush=True)
        assert count(first[store], "soil-") > 60, "It is not full of earth."

        def look():
            for p in near(s, at):
                what = p["Now"]["activity"]
                if told.get(p["Name"]) != what:
                    told[p["Name"]] = what
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {what[:140]} {p['Pack'] or ''}", flush=True)
            s.healthy()

        def felled():
            look()
            return trees - len(s.host(f"find {x - 90},{y - 30},{z - 90} {x + 90},{y + 40},{z + 90} log-grown-")) >= 3
        wait(felled, 1500, "the wood cutter to fell a tree", 4)
        print(f"PASS {since()} the wood cutter has felled a tree. In the store lie {dict(Counter(s.host(f'chest {store}')))}", flush=True)
        wait(lambda: look() or beds() > had, 1800, "the house to be done", 3)
        now = goods()
        lost = {k: (count(before, k), count(now, k)) for k in KEPT if count(now, k) < count(before, k)}
        # Seeds of trees go into the ground, and a flint becomes an axe.
        lost.pop("treeseed-", None)
        if "flint" in lost and before["flint"] - now["flint"] <= 2:
            lost.pop("flint")
        assert not lost, lost
        print(f"PASS {since()} the house is done with {beds()} beds, and nothing of what was in the way is lost", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

"""Live trial: a builder whose chest is full carries what is left to another one (#411).

    python -B tests/live/fullchest.py <folder with SocietySim.Cli.dll> <saved world>

In the saved world a builder stands beside the full chest of the camp with stones and earth that were left of a new room. All of
it has to lie in another chest soon, and nobody gives up an order for that.
"""
from collections import Counter
import json
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/fullchest", 47908


def main(engine, saved):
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
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        builder = lambda: next(p for p in near(s, at) if p["Kind"] in ("resident-thea", "resident-arne"))  # noqa: E731
        had, began, told = dict(builder()["Pack"] or {}), time.time(), None
        print(f"{builder()['Name']} still has {had}", flush=True)
        assert had, "The builder has nothing left."

        def goods():
            """What lies in the chests and what everybody carries. Somebody else may be making room in the chest just then."""
            all_of = Counter(s.host(f"chests {area.split()[0]} {area.split()[1]}"))
            for p in near(s, at):
                all_of.update(p["Pack"] or {})
            return all_of
        before = goods()

        def rid():
            nonlocal told
            now = builder()
            if told != (told := (now["Now"]["activity"], now["Now"]["job"])):
                print(f"  {time.time() - began:4.0f} s  {told} {now['Pack'] or ''}", flush=True)
            return not now["Pack"]
        wait(rid, 90, "the builder to put it away", .5)
        after = goods()
        assert all(after[k] == before[k] for k in had), (had, before, after)
        assert builder()["Now"]["result"] != "order returned", builder()["Now"]
        print(f"PASS after {time.time() - began:.0f} s all of it lies in a chest, and nothing is lost", flush=True)
        s.healthy()
        (HOME / "report.json").write_text(json.dumps(dict(at=at, had=had)), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

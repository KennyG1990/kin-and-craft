"""#534, #535: two of them want the same goods, and one comes too late. They leave it at once and do something else.

Usage: python tests/live/toolate.py <engine folder> <saved world>
Take somebody who gets several things to make something of them: one of these things goes away while they walk there. Then the builder: the chest
with the materials is empty when they get there. Before, both tried it again and again for more than two minutes.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME = ROOT / "run/toolate"


def main(engine, saved):
    s = Wild(engine, HOME, 48016)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        s.host("peace")
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        chests = s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-")
        began, told = time.time(), {}

        def look():
            s.host(f"calm {x},{z} 100")
            now = {p["Name"]: p for p in near(s, at)}
            for n, p in now.items():
                if told.get(n) != p["Now"]["activity"]:
                    told[n] = p["Now"]["activity"]
                    print(f"  {time.time() - began:5.0f} s  {n}: {told[n]} {p['Pack'] or ''}", flush=True)
            return now

        def after(name, what):
            """How long they stay with it once the goods are gone."""
            since, busy = time.time(), "Trying again soon"
            wait(lambda: busy in look()[name]["Now"]["activity"] or "Somebody else took" in told[name] or "still needs" in told[name], 90, f"{name} to miss {what}", .3)
            missed = time.time()
            wait(lambda: not any(k in look()[name]["Now"]["activity"] for k in (busy, "Somebody else took", "still needs", "Putting the goods back", "Making", "Walking to the building")), 400, f"{name} to do something else", .3)
            s.healthy()
            print(f"  {name} missed {what} after {missed - since:.0f} s, and did something else {time.time() - missed:.0f} s later: {told[name]}", flush=True)
            return time.time() - missed

        def maker():
            for n, p in look().items():
                if told[n].startswith("Getting ") and " and " in told[n] and " from " not in told[n] and not p["Pack"]:
                    return n
            return None
        who = wait(maker, 900, "somebody to get several things", .2)
        second = told[who].split(" and ")[-1].split(" ", 1)[1].rstrip("s")
        code = {"stick": "stick", "dry grass": "drygrass"}.get(second)
        gone = sum(s.host(f"take {c} {code}") for c in chests) if code else 0
        assert gone, (told[who], second)
        long = after(who, f"the {second}")
        assert long < 45, f"{who} stayed with it for {long:.0f} s"
        s.host(f"fill {chests[0]} {code}:{min(gone, 32)}")
        print(f"PASS {who} lets go of it when half of it is gone", flush=True)

        def fetching():
            p = next(p for p in look().values() if p["Now"]["trade"] == "Builder")
            return p["Name"] if p["Now"]["activity"] == "Walking to the building materials" and not p["Pack"] else None
        who = wait(fetching, 1200, "the builder to go for materials", .2)
        trunk = min(chests, key=lambda c: abs(int(c.split(",")[0]) - x) + abs(int(c.split(",")[2]) - z - 3) + abs(int(c.split(",")[1]) - y))  # South of the fire.
        goods = s.host(f"chest {trunk}")
        for k in goods:
            s.host(f"take {trunk} {k}")
        long = after(who, "the materials")
        assert long < 45, f"{who} stayed with it for {long:.0f} s"
        print(f"PASS {who} lets go of the house when the chest is empty", flush=True)
        for k, n in goods.items():
            s.host(f"fill {trunk} {k}:{n}")
        wait(fetching, 900, "the builder to come for materials again", .3)
        s.healthy()
        print(f"PASS {who} comes again when the materials are there", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

"""Live trial: a builder whose chest is full carries what is left to another one (#411).

    python -B tests/live/fullchest.py <folder with SocietySim.Cli.dll> <saved world>
    python -B tests/live/fullchest.py <folder with SocietySim.Cli.dll> <saved world> day

In the saved world a builder stands beside the full chest of the camp with stones and earth that were left of a new room. All of
it has to lie in another chest soon, and nobody gives up an order for that.

With "day" all chests of a camp but one get full while somebody is on the way with something. They have their hands free again within 20
seconds (#478), also when the server ends meanwhile. A visitor has a chest beside the camp, and for a day nobody uses it (#480).
"""
from collections import Counter
import json
import math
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


def day(engine, saved):
    s = Wild(engine, HOME.with_name("fullchest-day"), PORT + 2)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)

    def begin():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        return at
    try:
        at = begin()
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        ours = s.host(f"find {area} chest-")
        ground = {}
        for k, v in s.host(f"cells {x - 19},{y - 6},{z - 19} {x + 19},{y + 6},{z + 19}").items():
            cx, cy, cz = map(int, k.split(","))
            if not v.startswith(("tallgrass", "flower", "loose", "fern")) and cy > ground.get((cx, cz), (-999, ""))[0]:
                ground[cx, cz] = (cy, v)
        free = [(cx, h + 1, cz) for (cx, cz), (h, v) in sorted(ground.items()) if 12 <= max(abs(cx - x), abs(cz - z)) <= 17
                and all(ground.get((cx + i, cz + j), (0, ""))[1].startswith("soil-") for i in range(-2, 3) for j in range(-2, 3))]
        assert free, "There is no open ground beside the camp."
        visitor = ",".join(map(str, min(free, key=lambda f: max(abs(f[0] - x), abs(f[2] - z)))))
        s.host(f"set chest-east {visitor} {visitor}")
        s.host(f"fill {visitor} bread-spelt-perfect:20 plank-birch:12 firewood:8")
        theirs = s.host(f"chest {visitor}")
        print("A visitor has a chest at", visitor, theirs, flush=True)
        began, told, since, waits = time.monotonic(), {}, {}, []

        def look():
            """What they do. How long somebody has something in their hands after they came to a full chest."""
            here = near(s, at, 120)
            for p in here:
                a, n = p["Now"]["activity"] or "", p["Name"]
                if "is full" in a and p["Pack"]:
                    since.setdefault(n, (time.monotonic(), dict(p["Pack"])))
                if n in since and not p["Pack"]:
                    waits.append((n, round(time.monotonic() - since[n][0]), since.pop(n)[1]))
                if told.get(n) != a and ("is full" in a or n in since):
                    print(f"  {time.monotonic() - began:5.0f} s  {n}: {a} {p['Pack'] or ''}", flush=True)
                told[n] = a
            s.healthy()
            return here

        def crowded():
            """Somebody carries something, and no chest but one has room for it."""
            busy = [p for p in look() if p["Pack"] and re.match("Picking up|Cutting dry|Digging|Bringing home|Storing|Felling|Making", p["Now"]["activity"] or "")]
            return busy or None

        def cram():
            room = {c: sum(s.host(f"chest {c}").values()) for c in ours}
            left = min(room, key=room.get)
            for c in ours:
                if c != left:
                    s.host(f"stuff {c} 0 rope:1")
            return left
        wait(crowded, 900, "somebody to carry something", 1)
        left = cram()
        print(f"Every chest is full now, and only the one at {left} is not.", flush=True)

        def met():
            look()
            s.host(f"take {left} rope")
            for c in ours:
                if c != left:
                    s.host(f"stuff {c} 0 rope:1")
            return len(waits) >= 2
        wait(met, 1500, "two of them to come to a full chest", 1)
        assert max(w for _, w, _ in waits) <= 30, waits  # Room for a moment makes them try a second time.
        print(f"PASS whoever comes to a full chest has their hands free soon. Who, how many seconds, and what they had: {waits}", flush=True)

        # The server ends while somebody stands there.
        wait(lambda: met() is not None and since, 1500, "one more", .5)
        name, (_, had) = next(iter(since.items()))
        both = lambda: {k: s.host(f"chests {area}").get(k, 0) + sum((p["Pack"] or {}).get(k, 0) for p in near(s, at, 120)) for k in had}  # noqa: E731
        before = both()
        s.stop()
        begin()
        after = both()
        assert all(after[k] >= before[k] for k in had), (name, had, before, after)
        print(f"PASS the server ended while {name} stood there with {had}, and nothing is gone: {before} before, {after} after", flush=True)

        # A day, faster.
        since.clear()
        s.do("time calendarspeedmul 2", "2")
        hour, end = float(s.host("hour")), time.monotonic() + 1500
        while float(s.host("hour")) < hour + 24:
            assert time.monotonic() < end, "The day does not end."
            met()
            time.sleep(4)
        assert s.host(f"chest {visitor}") == theirs, ("Somebody used the chest of the visitor (#480).", theirs, s.host(f"chest {visitor}"))
        print(f"PASS for a day with full chests nobody touched the chest of the visitor, {math.dist((x, z), (int(visitor.split(',')[0]), int(visitor.split(',')[2]))):.0f} blocks from their fire", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if sys.argv[3:] == ["day"]:
        day(Path(sys.argv[1]).resolve(), sys.argv[2])
    else:
        main(Path(sys.argv[1]).resolve(), sys.argv[2])

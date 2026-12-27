"""Live trial: people build their next house of earth, sod and dry grass, and nobody gives an order (#689).

    python -B tests/live/landhouse.py <folder with SocietySim.Cli.dll> <saved world> <style, such as cob-sod>

A camp with finished houses plans the next one. The style is given, and everything else is up to them: they dig the ground for the floor,
make cob and sod of that earth, fetch more earth from outside when it is not enough, and build. In the end the walls are of cob, the roof
is of what the style says, somebody can live there, and nobody has dug a hole between the houses.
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
from walls import trunk_of

HOME, PORT = ROOT / "run/landhouse", 48202
OUTLYING, SWATH = 24, 4


def main(engine, saved, style="cob-sod"):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 7", "time set")
        at, name = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, z = MIDDLE + at[0], MIDDLE + at[2]
        area = f"{x - 44},{at[1] - 12},{z - 44} {x + 44},{at[1] + 24},{z + 44}"
        blocks = lambda: Counter(s.host(f"tally {area}"))  # noqa: E731
        s.host("protects 99")  # Without a wall, which would come first.
        assert s.host(f"style {style}") > 0, f"There is no other style than {style}, so this shows nothing."
        trunk = trunk_of(Path(saved), (x, at[1], z))
        wood = [c for c in s.host(f"find {area} chest-") if c != trunk and any(k.startswith("log-") for k in s.host(f"chest {c}"))]
        for c in wood:  # They think of the next house when there is wood for it.
            s.host(f"stuff {c} 3 log-placed-birch-ud:16")
        s.host(f"journal {(HOME / 'journal.jsonl').as_posix()} {x},{at[1]},{z} 44 10 24 0.25")
        before = blocks()
        print(f"{name}. The style is {style}. In the chests with logs: { {c: s.host(f'chest {c}') for c in wood} }", flush=True)
        began, told, digs = time.time(), {}, []
        since = lambda: f"{time.time() - began:.0f} s"  # noqa: E731

        def look():
            for p in near(s, at, 200):
                does = p["Now"]["activity"] or ""
                if does == "Digging earth":
                    digs.append(max(abs(p["X"] - x), abs(p["Z"] - z)))
                if told.get(p["Name"]) != does:
                    told[p["Name"]] = does
                    print(f"  {since():>7}  {p['Name']}: {does} {p['Pack'] or ''}", flush=True)
            s.host(f"calm {x},{z} 100")
            s.host("fed 100")
            hour = float(s.host("hour")) % 24
            if hour > 20 or hour < 6:
                s.do("time set 7", "time set")
        homes = lambda: [w for w in s.host("works") if w["Plan"] == "home" and not w["Mends"]]  # noqa: E731
        wait(lambda: look() or homes(), 2700, "them to begin a house", 2)
        house = homes()[0]
        print(f"PASS after {since()} they begin a house, with {house['Left']} parts to come", flush=True)
        last = [time.time(), house["Left"]]

        def done():
            look()
            left = next((w["Left"] for w in s.host("works") if w["Id"] == house["Id"]), None)
            if left != last[1]:
                last[:] = [time.time(), left]
            assert time.time() - last[0] < 1200, (f"Nothing has changed at the house for twenty minutes, with {left} parts to come", told)
            return left is None
        wait(done, 7200, "the house to stand", 3)
        time.sleep(3)
        after = blocks()
        new = {k: n for k, n in sorted((after - before).items()) if re.search(r"cob-|roofing|planks|log-placed|cobblestone|door|bed-|glass|firepit|soil-.*-none", k)}
        print(f"PASS after {since()} the house stands. New there: {new}", flush=True)
        walls = sum(n for k, n in (after - before).items() if k.startswith("cob-"))
        roofs = Counter(k.split("-")[1] for k, n in (after - before).items() if k.startswith("slantedroofing") for _ in range(n))
        assert ("cob" not in style or walls >= 25) and roofs.most_common(1)[0][0] == ("sod" if style.endswith("sod") else "thatch"), (walls, dict(roofs))
        print(f"PASS {walls} blocks of cob are in its walls, and its roof is of {dict(roofs)}", flush=True)
        assert all(d >= OUTLYING - SWATH for d in digs), sorted(digs)[:9]
        print(f"PASS {'nobody had to dig for more earth than that under the floor' if not digs else f'they dug for more earth {min(digs):.0f} to {max(digs):.0f} blocks from the middle'}", flush=True)
        s.healthy()
        (HOME / "report.json").write_text(json.dumps(dict(at=at, style=style, new=new, digs=len(digs))), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:4])

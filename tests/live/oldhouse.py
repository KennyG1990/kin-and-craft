"""Live trial: a camp takes down a house in which nobody lives any more (#454).

    python -B tests/live/oldhouse.py <folder with SocietySim.Cli.dll> <saved world>

In the saved world a camp has some houses. Only those who live with the builder stay alive. Nobody new comes. After six days they take it down from the roof to the ground, and
what it was made of lies in the chests afterwards. Nobody touches the other houses.
"""
import math
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/oldhouse", 47928
PARTS = "slantedroof|planks-|log-placed|debarkedlog|door-|bed-|chest-|packeddirt|cobble|daub"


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
        s.do("time calendarspeedmul 0.5", "0.5")
        s.do("time set 8", "time set")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        beds = lambda: {tuple(int(n) for n in k.split(",")): h for v in s.host("homes") for k, h in v["Beds"].items()}  # noqa: E731
        where = wait(lambda: (b := beds()) and all(b.values()) and b, 90, "the houses", 2)

        def home(p):
            a, b, c = [int(n) for n in p["Home"].split(",")]
            return where.get((MIDDLE + a, b, MIDDLE + c))
        inside = {}
        for p in near(s, at):
            inside.setdefault(home(p), []).append(p)
        # Two of them may become a couple, and then a third one moves to a free house. So only those who live with the builder are left, and
        # the other houses are empty.
        gone = [p for h, those in inside.items() if all(p["Now"]["trade"] != "Builder" for p in those) for p in those]
        for p in gone:
            print(f"{p['Name']} of house {home(p)} dies.", flush=True)
            s.host(f"hurt {p['Id']} 99")
        names = {p["Name"] for p in gone}
        wait(lambda: not any(p["Name"] in names for p in near(s, at)), 60, "them to be gone", 2)
        lived = {home(p) for p in near(s, at)}
        empty = {h: [b for b in where if where[b] == h] for h in set(where.values()) - lived}
        assert len(empty) > 1, ("Every house may have somebody in it soon, so this shows nothing.", where, lived)
        print(f"{len(near(s, at))} people, {len(where)} beds in {len(set(where.values()))} houses. Empty: {empty}", flush=True)
        cells = lambda: s.host(f"cells {area} {PARTS}")  # noqa: E731
        stock = lambda: {c: n for c, n in s.host(f"chests {area}").items() if re.match(PARTS, c)}  # noqa: E731
        # Somebody has put a barrel into the smallest of them. It is not theirs, so this house stays, and the other one comes down.
        kept = min(empty, key=lambda h: len(empty[h]))
        bx, by, bz = empty[kept][0]
        full = s.host(f"cells {bx - 3},{by - 1},{bz - 3} {bx + 3},{by + 1},{bz + 3} .")
        spots = [(bx + i, by, bz + j) for i in range(-3, 4) for j in range(-3, 4) if not {f"{bx + i},{by},{bz + j}", f"{bx + i},{by + 1},{bz + j}"} & full.keys()
                 and re.match("planks|packeddirt|cobble|drypacked", full.get(f"{bx + i},{by - 1},{bz + j}", ""))]
        spot = ",".join(map(str, min(spots, key=lambda c: math.dist(c, (bx, by, bz)))))
        s.host(f"set barrel {spot} {spot}")
        before, had = cells(), stock()
        said = lambda what: next((line for line in s.text().splitlines() if re.search(what, line)), None)  # noqa: E731
        time.sleep(50)  # They have to see first that it is empty.
        assert not said("takes down the old house"), "It has not been empty for six days yet."
        s.do("time add 7 days", "")
        s.do("time set 8", "time set")
        news, seen = [], set()

        def tell():
            for line in s.text().splitlines():
                if "Village: " in line and "HOST" not in line and line not in seen:
                    seen.add(line)
                    news.append(line.split("Village: ")[-1])
                    print("  >", news[-1][:160], flush=True)

        def decided():
            # A house that somebody was still building may have been finished meanwhile.
            nonlocal where
            s.healthy()
            tell()
            if not said("takes down the old house"):
                where = beds() or where
                return False
            return True
        try:
            wait(decided, 300, "them to decide", 1)
        except TimeoutError:
            print({p["Name"]: (home(p), p["Now"]["activity"]) for p in near(s, at)}, [line[-160:] for line in s.text().splitlines() if "Village: " in line and "HOST" not in line][-6:], flush=True)
            raise
        print("  " + said("takes down the old house").split("Village: ")[-1], flush=True)
        began, steps, restart = time.monotonic(), {}, True

        def look():
            for p in near(s, at):
                now = [p["Now"][k] for k in ("activity", "lacking")]
                if p["Now"]["trade"] == "Builder" and steps.get(p["Name"]) != now:
                    steps[p["Name"]] = now
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            s.healthy()
            tell()
            nonlocal restart
            if restart and steps and len(gone := before.keys() - cells().keys()) >= 40:
                restart = False
                s.stop()
                s.start()
                s.join(FOUNDER, (MIDDLE + at[0], at[1] + 6, MIDDLE + at[2]))
                s.do("time calendarspeedmul 0.5", "0.5")
                settled(s, at)
                now = before.keys() - cells().keys()
                assert now >= gone, "A part of the old house is there again."
                print(f"PASS a restart when {len(gone)} parts were gone", flush=True)
                steps.clear()
            return said("took down the old house")
        wait(look, 2400, "the house to be gone", 3)
        assert not any("wants a house" in n or "wants a roof" in n for n in news[news.index(next(n for n in news if "takes down" in n)):]), ("They take a house down and want another one.", news)
        assert not restart, "It was done before the server could end in the middle of it."
        time.sleep(20)  # What the builder still carries goes into a chest.
        after, has = cells(), stock()
        # They also take up the beds that they began with. Those stood in the grass, on the same level as this floor.
        old = [b for b, h in where.items() if b not in beds()]
        gone = {k: v for k, v in before.items() if k not in after and min(math.dist((int(k.split(",")[0]), int(k.split(",")[2])), (b[0], b[2])) for b in old) < 12}
        more = {c: n - had.get(c, 0) for c, n in has.items() if n > had.get(c, 0)}
        left = beds()
        assert len(set(left.values())) == len(set(where.values())) - 1 and len(left) < len(where), (left, where)
        assert all((MIDDLE + a, b, MIDDLE + c) in left for a, b, c in ([int(n) for n in p["Home"].split(",")] for p in near(s, at))), "Somebody lost their bed."
        assert len(gone) >= 40, gone
        ground = {b: h for b, h in where.items() if b not in left}
        near_by = [k for k in after if any(abs(int(k.split(",")[0]) - b[0]) < 3 and abs(int(k.split(",")[2]) - b[2]) < 3 and int(k.split(",")[1]) >= b[1] for b in ground)]
        assert not near_by, near_by
        assert s.host(f"cells {spot} {spot} barrel") and all(b in left for b in empty[kept]), "They took down the house with the barrel in it."
        # No pit stays where the floor was.
        level = {b[1] - 1 for b in ground}
        floor = [k for k in gone if int(k.split(",")[1]) in level and not gone[k].startswith("bed-")]
        x1, x2, z1, z2 = [f(int(k.split(",")[i]) for k in gone) for i in (0, 2) for f in (min, max)]
        there = s.host(f"cells {x1},{min(level)},{z1} {x2},{max(level)},{z2} .")
        holes = [k for k in floor if k not in there]
        assert not holes, holes
        assert sum(more.values()) >= len(gone) / 2, (len(gone), more)
        print(f"PASS after {(time.monotonic() - began) / 60:.0f} minutes the old house is gone: {len(gone)} parts. In the chests there is more of {more}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

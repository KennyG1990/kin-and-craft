"""Live trial: ten days of a camp with a herd in its pen and two tame wolves (#366, #368).

    python -B tests/live/farm.py <folder with SocietySim.Cli.dll> <a world in which pen.py ended> [days]

Nobody gives an order. The animals stay in the pen and are fed, wild wolves that prowl around the fence get to none of them, and the tame
ones bite neither animals nor people.
"""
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

HOME, PORT, SPEED = ROOT / "run/farm", 47906, 2.5
WILD, TAME = "game:wolf-eurasian-adult-male", "villagersample:tamewolf-adult-"
HARM = "drifter|shiver|bowtorn|locust|wolf|bear|hyena"


def main(engine, saved, days):
    s = Wild(engine, HOME, PORT)
    for folder in ("Saves", "ModData", "ModConfig"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 7", "time set")
        s.do(f"time calendarspeedmul {SPEED}", str(SPEED))
        # The one with a pen.
        for at, _ in camps(s):
            visit(s, at)
            x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
            area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
            if heads := s.host(f"find {area} trough-genericwood-large-head"):
                break
        else:
            raise AssertionError("No camp has a pen.")
        settled(s, at)
        trough = heads[0]
        tx, ty, tz = (int(n) for n in trough.split(","))
        gate = s.host(f"find {area} roughhewnfencegate-")[0]
        gx, _, gz = (int(n) for n in gate.split(","))
        posts = [[int(n) for n in p.split(",")] for p in s.host(f"find {tx - 7},{ty - 2},{tz - 7} {tx + 7},{ty + 2},{tz + 7} roughhewnfence")]
        west, east, north, south = (f(p[k] for p in posts) for k in (0, 2) for f in (min, max))

        def herd():
            # A fence is a row of poles in the middle of its places, and an animal can lean on it from either side.
            return {a["Id"]: a for a in s.host(f"herd {tx},{tz} 7") if within(a) and not re.search(HARM, a["Code"])}
        within = lambda a: west + .5 < a["X"] < east + .5 and north + .5 < a["Z"] < south + .5  # noqa: E731
        shut = lambda: "closed" in s.host(f"cells {gate} {gate}")[gate]  # noqa: E731
        inside = lambda c: sum((s.host("chest " + c) or {}).values())  # noqa: E731
        # In a world from before #436 the gate stands open, and a wild one may have walked in.
        wait(shut, 180, "the gate to be shut", 1)
        first = wait(lambda: len(h := herd()) >= 3 and h, 60, "the herd", 1)
        breeder = next(p for p in near(s, at) if p["Now"]["trade"] == "Breeder")
        tame = [s.host(f"spawn {TAME}{sex} {int(breeder['X']) + 2},{int(breeder['Y'])},{int(breeder['Z'])}") for sex in ("female", "male")]
        print("In the pen:", sorted(a["Code"] for a in first.values()), "and two tame wolves with", breeder["Name"], flush=True)

        well, bites, guests, filled, seen = {}, [], 0, 0, dict(count=len(first), food=inside(trough), low=0)
        began = time.time()

        def spot(i):
            return s.host(f"there {i}")

        def look(prowler=None):
            """Who has lost health since a moment ago, and what stood beside them."""
            nonlocal filled
            s.healthy()
            if not prowler:
                s.host(f"calm {x},{z} 100")
            animals, here = herd(), near(s, at)
            pack = {i: p for i in tame if (p := spot(i)) and p["Alive"]}
            wild = spot(prowler) if prowler else None
            for i, name in [*((i, a["Code"]) for i, a in animals.items()), *((p["Id"], p["Name"]) for p in here)]:
                if not (it := spot(i)):
                    continue
                if it["Health"] < well.get(i, 0) - .4:
                    by = {n: round(math.dist((it["X"], it["Z"]), (w["X"], w["Z"])), 1) for n, w in [*pack.items(), *([("wild", wild)] if wild else [])]}
                    bites.append((name, round(well[i] - it["Health"], 1), by))
                    print(f"  {time.time() - began:5.0f} s  {name} lost {bites[-1][1]} health, wolves at {by}", flush=True)
                well[i] = it["Health"]
            # One that grows up is another animal for the game, so it can be missing for a moment.
            seen["low"] = seen["low"] + 1 if len(animals) < seen["count"] else 0
            assert seen["low"] < 4, f"There were {seen['count']} animals in the pen, and now there are {len(animals)}: {animals}"
            seen["count"] = max(seen["count"], len(animals))
            # Those that were born here are tamer than their parents. Another wild one has come in through the gate.
            seen["wild"] = seen.get("wild", 0) + 1 if sum(a["Generation"] == 0 for a in animals.values()) > len(first) else 0
            assert seen["wild"] < 3, f"A wild one is in the pen: {animals}"
            seen["open"] = 0 if shut() else seen.get("open") or time.time()
            assert not seen["open"] or time.time() - seen["open"] < 60, "The gate has stood open for a minute."
            food = inside(trough)
            filled += food > seen["food"]
            seen["food"] = food
            return animals

        for day in range(1, days + 1):
            until = time.time() + 24 * 60 / SPEED
            if day % 2 == 0:
                # A wild one just outside the fence, where the herd is, for a minute and a half, while the breeder goes in and out.
                a = min(herd().values(), key=lambda a: min(a["X"] - west, east - a["X"], a["Z"] - north, south - a["Z"]))
                ax, az = int(a["X"]), int(a["Z"])
                _, wx, wz = min((a["X"] - west, west - 5, az), (east - a["X"], east + 5, az), (a["Z"] - north, ax, north - 5), (south - a["Z"], ax, south + 5))
                ground = s.host(f"lay {wx},{wz} 2 1")
                spots = [(h, i, j) for j, row in enumerate(ground) for i, h in enumerate(row) if h is not None]
                h, i, j = min(spots, key=lambda t: abs(t[0] - ty))
                wolf = s.host(f"spawn {WILD} {wx - 2 + i},{h + 1},{wz - 2 + j}")
                closest, stop = 99, time.time() + 90
                while time.time() < stop and (w := spot(wolf)) and w["Alive"]:
                    look(wolf)
                    closest = min(closest, *(math.dist((w["X"], w["Z"]), (a["X"], a["Z"])) for a in herd().values()))
                    time.sleep(1.5)
                if w := spot(wolf):
                    assert not within(w), "The wild wolf is in the pen."
                    s.host("gone " + wolf)
                guests += closest < 12
                print(f"  Day {day}: a wild wolf came as close as {closest:.0f} blocks to one of the herd, and {'is still there' if w and w['Alive'] else 'was killed'} after {90 - stop + time.time():.0f} s", flush=True)
                s.host("heal")
            while time.time() < until:
                animals = look()
                time.sleep(6)
            print(f"  Day {day}: {seen['food']} hay in the trough, filled {filled} times so far, and in the pen: " +
                  ", ".join(f"{a['Code']} (ate {a['Eaten']:.0f})" for a in sorted(animals.values(), key=lambda a: a["Code"])), flush=True)
        animals = look()
        fed = [a["Eaten"] for a in animals.values()]  # A pen may hold only young ones.
        assert len(animals) >= len(first) and filled >= 2 and fed and all(n > 0 for n in fed), (filled, animals)
        print(f"PASS after {days} days {len(animals)} animals are in the pen, none was missing in between, no wild one came in, the gate was never left open, and the trough was filled {filled} times", flush=True)
        kinds = {a["Code"] for a in animals.values()} | {a["Code"] for a in first.values()}
        assert guests >= 1, "No wild wolf came near the pen, so this shows nothing."
        assert not [b for b in bites if b[0] in kinds], bites
        print(f"PASS wild wolves came to the fence {guests} times, and got to no animal", flush=True)
        tamed = [b for b in bites if any(n != "wild" and d < 3 for n, d in b[2].items()) and b[2].get("wild", 99) > 4]
        alive = [i for i in tame if (p := spot(i)) and p["Alive"]]
        assert not tamed and alive, (tamed, alive)
        print(f"PASS the tame wolves lived among them all the time and bit nobody. Other wounds: {bites}", flush=True)
        s.healthy()
        (HOME / "report.json").write_text(json.dumps(dict(days=days, bites=bites, filled=filled)), "utf-8")
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 10)

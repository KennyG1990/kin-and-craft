"""Live trial: a guard walks around the houses and not into them (#630), nobody walks in circles, and the wood for the hearth of a house
stays with the building materials while a cook roasts (#628).

    python -B tests/live/rounds.py <folder with SocietySim.Cli.dll> <saved world> [minutes]

The saved world has a camp with a guard, a cook, some houses, and one that they are building. Nobody gets an order. Everybody is watched ten
times a second. Whoever comes back to where they just were, all the way around and without a stop, walks in circles.
"""
from pathlib import Path
import math
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/rounds", 48114


def circles(track, longest=10, least=3.5, most=14):
    """The moments at which somebody comes back to where they just were, all the way around and without a stop. Whoever turns back does not."""
    path = [track[0]] if track else []
    for t, x, z in track:
        if math.hypot(x - path[-1][1], z - path[-1][2]) >= .25:
            path.append((t, x, z))
    found = []
    for n, (t, x, z) in enumerate(path):
        far = turned = 0
        for k in range(n - 1, 0, -1):
            (t1, x1, z1), (t0, x0, z0) = path[k + 1], path[k]
            far += math.hypot(x1 - x0, z1 - z0)
            if t - t0 > longest or far > most or t1 - t0 > 1:
                break
            before = math.atan2(z0 - path[k - 1][2], x0 - path[k - 1][1])
            turned += (math.atan2(z1 - z0, x1 - x0) - before + math.pi) % (2 * math.pi) - math.pi
            if far >= least and abs(turned) > 5 and math.hypot(x - x0, z - z0) < .7:
                if not found or t - found[-1][0] > 4:
                    found.append((t, round(x - MIDDLE, 1), round(z - MIDDLE, 1), round(far, 1), round(t - t0, 1)))
                break
    return found


def main(engine, saved, minutes=14):
    ring = [(n / 10, 2 + (1 if n // 5 % 4 in (1, 2) else 0), 2 + (1 if n // 5 % 4 in (2, 3) else 0)) for n in range(100)]
    assert circles(ring) and not circles([(n / 10, n / 5, 0) for n in range(100)]) and not circles([(n / 10, 1, 1) for n in range(100)]) \
        and not circles([(n / 10, abs(n - 50) / 5, 0) for n in range(100)]), "This trial cannot tell a circle from a way."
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
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 30},{z + 48}"
        roofs = {(int(c.split(",")[0]), int(c.split(",")[2])) for c in s.host(f"find {area} slantedroofing")}
        guards = {p["Name"] for p in near(s, at, 120) if p["Now"]["trade"] == "Guard"}
        assert len(roofs) > 40 and guards, (len(roofs), guards)
        goods = {c: s.host(f"chest {c}") for c in s.host(f"find {area} chest-")}
        # Raw meat lies with what they find, and wood for one hearth with the building materials. Nowhere else is any, but there are logs.
        for c in goods:
            for kind in ("firewood", "agedfirewood", "redmeat", "bushmeat", "poultry"):
                s.host(f"take {c} {kind}")
        s.host("rain 0")
        finds = max((c for c in goods), key=lambda c: sum(n for k, n in goods[c].items() if k.startswith(("flint", "stone-", "stick"))))
        s.host(f"take {finds} stone-")
        s.host(f"fill {finds} redmeat-raw:8 firestarter:1")
        told, began, inside, taken, roasts, watched, rings = {}, time.monotonic(), {}, [], 0, 0, []
        track = {}
        s.host("trace")
        print("Meat for them at", finds, s.host(f"chest {finds}"), "The guards:", guards, flush=True)
        stocked = None
        while time.monotonic() - began < minutes * 60:
            clock = time.monotonic() - began
            here = near(s, at, 120)
            for p in here:
                now = p["Now"]["activity"] or ""
                if told.get(p["Name"]) != now:
                    if re.search("firewood|oast|meat|house|ridge|roof", now):
                        print(f"  {clock:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                    if stocked and re.match(r"Getting \d+ firewood from the building materials", now):
                        taken.append((round(clock), p["Name"]))
                    roasts += now.startswith("Roasting")
                    told[p["Name"]] = now
                if p["Name"] in guards and now == "Keeping watch":
                    watched += 1
                    if all((int(p["X"]) + a, int(p["Z"]) + b) in roofs for a in (-1, 0, 1) for b in (-1, 0, 1)):  # Under the eaves is outside.
                        inside.setdefault(p["Name"], []).append((round(clock), round(p["X"] - MIDDLE, 1), round(p["Z"] - MIDDLE, 1)))
            # The house gets its wood as soon as somebody looks for the chest that it is built from.
            if stocked is None and (chest := next((c for c in s.host(f"find {area} chest-") if s.host(f"chest {c}").get("firewood", 0) >= 4 and c != finds), None)):
                stocked = chest
                print(f"  {clock:5.0f} s  The wood for the hearth lies at {chest}", flush=True)
            for name, new in s.host("trace").items():
                old = track.setdefault(name, [])
                old.extend(new)
                for ring_ in circles(old):
                    print(f"  {clock:5.0f} s  {name} walks in circles: {ring_}, {told.get(name)}", flush=True)
                    rings.append((name, told.get(name), *ring_))
                    old.clear()
                    break
                track[name] = old[-120:]
            s.healthy()
            time.sleep(.7)
        assert watched > 100, f"The guard was only seen {watched} times."
        assert not inside, ("A guard on their round was in a house.", inside)
        print(f"PASS in {minutes} minutes {guards} were seen {watched} times on their round, and never in a house", flush=True)
        assert not rings, ("Somebody walked in circles.", rings)
        print("PASS nobody walked in circles", flush=True)
        assert roasts, "Nobody roasted the meat."
        assert not taken, ("Somebody took the wood of the house.", taken)
        print(f"PASS they roasted {roasts} times, and the wood for the house stayed there. It lies at {stocked}", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world with a guard and a house that is not done.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 14)

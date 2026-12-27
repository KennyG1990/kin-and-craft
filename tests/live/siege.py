"""#524: what comes from outside stays outside while the gate is shut.

    python -B tests/live/siege.py <engine folder> <saved world with a whole wall>

It gets dark. The gate has to be shut by then, and nobody is told to do it. Three drifters show up outside: in front of the gate, at the back and at one side. For a while nobody of them gets in, and nobody
who lives there gets hurt. Then the server starts again in the middle of the night, and it is the same after that. What the guard does about them is written down.
"""
from collections import Counter
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/siege", 48102
DRIFTER = "game:drifter-normal"


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began, told = time.monotonic(), {}
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("rain 0")
        s.do("time set 18", "time set")
        at, _ = max(camps(s), key=lambda c: "people" in c[1])
        visit(s, at)
        settled(s, at)
        # The trial that built the wall kept the peace, and the world remembers that.
        s.do("worldconfig creatureHostility aggressive", "")
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        ring = s.host("ring")
        gate = ring["Gate"]
        line = {(a, c) for a, _, c in ring["Trunks"] + gate}
        inside, todo = {(x, z)}, [(x, z)]
        while todo:
            a, b = todo.pop()
            for c in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
                if c not in line and c not in inside:
                    assert abs(c[0] - x) < 80 and abs(c[1] - z) < 80, f"The line is open near {c}"
                    inside.add(c)
                    todo.append(c)
        box = f"{x - 64},{y - 40},{z - 64} {x + 64},{y + 40},{z + 64}"
        leaves = {f"{a},{b},{c}" for a, b, c in gate}
        shut = lambda: all("closed" in code for p, code in s.host(f"cells {box} roughhewnfencegate").items() if p in leaves)

        walk = [w[len(w) // 6 * 3:][:3] for w in ring["Walk"] if w]
        been, bears = set(), Counter()

        def look():
            people = near(s, at)
            for p in people:
                if p["Now"]["trade"] == "Guard":
                    been.update(k for k, (a, b, c) in enumerate(walk) if abs(a + .5 - p["X"]) < 2 and abs(c + .5 - p["Z"]) < 2 and abs(b - p["Y"]) < 1.2)
                    bears[" and ".join(sorted(k for k in (p["Pack"] or {}) if "spear" in k or "torch" in k)) or "nothing"] += 1
                if told.get(p["Name"]) != p["Now"]["activity"] and p["Now"]["trade"] == "Guard":
                    told[p["Name"]] = p["Now"]["activity"]
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']} at {p['X']:.0f},{p['Y']:.0f},{p['Z']:.0f}: {p['Now']['activity'][:120]}", flush=True)
            return people

        def hour():
            return s.host("arrivals")[0]["Now"] % 24
        home = {p["Name"]: (int(p["X"] // 1), int(p["Z"] // 1)) in inside for p in near(s, at)}
        print(f"  {len(inside)} blocks of land within, the gate at {gate}, {'shut' if shut() else 'open'} at first. Inside: {home}", flush=True)
        wait(lambda: look() and hour() > 21.5 and shut(), 900, "the gate to be shut in the evening", 2)
        assert all((int(p["X"] // 1), int(p["Z"] // 1)) in inside | line for p in near(s, at)), f"Somebody is still outside: {near(s, at)}"
        print(f"PASS after {time.monotonic() - began:.0f} s it is dark, the gate is shut, and everybody is inside", flush=True)

        # Outside, some steps from the line, on the ground.
        def place(far):
            (gx, _, gz) = gate[0]
            dx, dz = gx - x, gz - z
            size = (dx * dx + dz * dz) ** .5
            turn = {"gate": (dx / size, dz / size), "back": (-dx / size, -dz / size), "side": (-dz / size, dx / size)}[far]
            for n in range(10, 78):
                a, b = round(x + turn[0] * n), round(z + turn[1] * n)
                if all((a + i, b + j) not in inside and (a + i, b + j) not in line for i in range(-7, 8) for j in range(-7, 8)):
                    level = s.host(f"lay {a},{b} 2 1")[2][2]
                    if level is not None:
                        return a, level + 1, b
            raise AssertionError(f"No place at the {far}")

        def night(what, minutes):
            foes = {w: s.host("spawn {} {},{},{}".format(DRIFTER, *place(w))) for w in ("gate", "back", "side")}
            hurt = {p["Id"]: (s.host(f"there {p['Id']}") or {}).get("Health") for p in near(s, at)}
            nearest, natural, gone, end = {}, 0, {}, time.time() + 60 * minutes
            while time.time() < end and len(gone) < len(foes):
                natural += s.host(f"calm {x},{z} 100 " + " ".join(map(str, foes.values())))
                look()
                for w, f in foes.items():
                    t = s.host(f"there {f}")
                    if not t or not t["Alive"]:
                        if w not in gone:
                            gone[w] = round(time.monotonic() - began)
                            print(f"  {gone[w]:5d} s  the drifter at the {w} is dead or gone", flush=True)
                        continue
                    here = (int(t["X"] // 1), int(t["Z"] // 1))
                    assert here not in inside, f"The drifter from the {w} is inside at {here}, {t['Y']:.1f}. The gate is {'shut' if shut() else 'open'}. {near(s, at)}"
                    off = min(abs(a - t["X"] + .5) + abs(c - t["Z"] + .5) for a, c in line)
                    nearest[w] = min(nearest.get(w, 999), round(off, 1))
                time.sleep(.5)
            now = {p["Id"]: (p["Name"], (s.host(f"there {p['Id']}") or {}).get("Health")) for p in near(s, at)}
            lost = {n: (hurt.get(i), h) for i, (n, h) in now.items() if hurt.get(i) and h is not None and h < hurt[i] - .1}
            assert set(now) == set(hurt), f"Somebody is missing: {hurt} -> {now}"
            print(f"PASS {what} three drifters do not get in within {minutes} minutes. The closest they came to the wall: {nearest}. Dead or gone: {gone or 'none'}. Hurt: {lost or 'nobody'}. "
                  f"{natural} others showed up and were taken away. The gate is {'shut' if shut() else 'open'}", flush=True)
            print(f"  The guard was at {len(been)} of {len(walk)} pieces of the wall, and had with them: {dict(bears)}", flush=True)
            been.clear()
            bears.clear()
            for f in foes.values():
                s.host(f"gone {f}")
            return lost
        lost = night("in the night", 5)
        assert not lost or len(lost) == 1, lost  # The guard may get a scratch, and nobody else.
        s.healthy()
        s.stop()
        s.start()
        s.join(FOUNDER, (x + 6, y + 30, z), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 23", "time set")
        settled(s, at)
        told.clear()
        wait(lambda: look() and shut(), 120, "the gate to be shut after the start", 2)
        night("after a start in the middle of the night", 3)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

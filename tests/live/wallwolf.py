"""#525: a tame wolf goes along with its guard, all the way around the wall.

    python -B tests/live/wallwolf.py <engine folder> <saved world with a whole wall> [night]

A guard walks the round on the wall, and gets a tame wolf. The trial writes down how far the two are from each other, whether the wolf is on the wall or at its foot, and whether it ever gets outside. With
night it is dark, and the gate is shut.
"""
import math
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT, TAME = ROOT / "run/wallwolf", 48182, "kinandcraft:tamewolf-adult-male"
CLOSE = 16  # From here on it has fallen behind.


def main(engine, saved, night=False):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("rain 0")
        s.do(f"time set {22 if night else 9}", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        at, _ = max(camps(s), key=lambda c: "people" in c[1])
        visit(s, at)
        settled(s, at)
        s.host("peace")
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        ring = s.host("ring")
        line = {(a, c) for a, c in ring["Columns"]}
        inside, todo = {(x, z)}, [(x, z)]
        while todo:
            a, b = todo.pop()
            for c in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
                if c not in line and c not in inside:
                    assert abs(c[0] - x) < 80 and abs(c[1] - z) < 80, f"The line is open near {c}"
                    inside.add(c)
                    todo.append(c)
        walk = [w[len(w) // 6 * 3:][:3] for w in ring["Walk"] if w]
        guards = lambda: [p for p in near(s, at) if p["Now"]["trade"] == "Guard"]  # noqa: E731
        guard = wait(lambda: next((p for p in guards() if (p["Now"]["activity"] or "").startswith("Keeping watch")), None), 900, "a guard on the round", 2)
        wolf = s.host(f"spawn {TAME} {int(guard['X'])},{math.ceil(guard['Y'])},{int(guard['Z'])}")
        print(f"{guard['Name']} is at {guard['X']:.0f},{guard['Y']:.0f},{guard['Z']:.0f}. The wolf comes to them. The walk has {len(walk)} pieces", flush=True)
        wait(lambda: s.host("there " + wolf), 20, "the wolf", 1)
        began, been, looks, out, lost, longest, says = time.monotonic(), set(), [], 0, None, 0, 0
        # A round takes as long as it takes. When the guard has been at most of the pieces it is enough.
        while time.monotonic() - began < 2400 and len(been) * 5 < len(walk) * 4:
            s.host(f"calm {x},{z} 100")
            s.healthy()
            g, w = next(p for p in guards() if p["Name"] == guard["Name"]), s.host("there " + wolf)
            now = time.monotonic() - began
            assert w and w["Health"] > 0, "The wolf is gone."
            for k, (a, b, c) in enumerate(walk):
                if abs(a + .5 - g["X"]) < 2 and abs(c + .5 - g["Z"]) < 2 and abs(b - g["Y"]) < 1.2:
                    been.add(k)
            off = math.hypot(g["X"] - w["X"], g["Z"] - w["Z"])
            here = (math.floor(w["X"]), math.floor(w["Z"]))
            high = here in line
            looks.append((off, high))
            out = 0 if here in inside or high else out + 1
            assert out < 8, f"The wolf is outside at {here}, and the guard at {g['X']:.0f},{g['Y']:.0f},{g['Z']:.0f}"
            if off > CLOSE:
                lost = lost or now
                longest = max(longest, now - lost)
            else:
                lost = None
            if now - says > 30:
                says = now
                print(f"  {now:5.0f} s  {len(been):2d} of {len(walk)}  {g['Now']['activity'][:40]} at {g['X']:.0f},{g['Y']:.0f},{g['Z']:.0f}. The wolf is {off:.0f} blocks away at {w['X']:.0f},{w['Y']:.0f},{w['Z']:.0f}{', on the wall' if high else ''}", flush=True)
            assert longest < 120, f"The guard goes on without the wolf: {off:.0f} blocks. It is at {w['X']:.0f},{w['Y']:.0f},{w['Z']:.0f}, the guard at {g['X']:.0f},{g['Y']:.0f},{g['Z']:.0f}"
            time.sleep(1.2)
        assert len(been) * 5 >= len(walk) * 4, f"The guard was at {len(been)} of {len(walk)} pieces only."
        near_ = sum(off <= CLOSE for off, _ in looks) / len(looks)
        print(f"PASS the guard has been at {len(been)} of {len(walk)} pieces in {time.monotonic() - began:.0f} s", flush=True)
        print(f"  the wolf was within {CLOSE} blocks for {near_:.0%} of the time, on the wall for {sum(h for _, h in looks) / len(looks):.0%}, and behind for {longest:.0f} s at most", flush=True)
        assert near_ > .85, near_
        print("PASS the wolf goes along, and never gets outside", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2], "night" in sys.argv[3:])

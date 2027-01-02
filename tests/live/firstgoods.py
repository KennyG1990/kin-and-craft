"""In a founded village a cook has a fire pit and three empty chests beside it. The pot, the bowls and the grain lie only in the chest that all of them
share. The cook takes one of the empty chests, fetches what they need, and cooks (#913). A chest with something else in it stays as it is.

    python -B tests/live/firstgoods.py <engine folder> <saved world with village.json>
"""
from pathlib import Path
import sys

from newcomers import World
from server import ROOT, wait
from sharedchest import morning, put_up, settled

HOME, PORT = ROOT / "run/firstgoods", 48272
GOODS = "claypot-blue-fired:1 bowl-blue-fired:4 grain-spelt:16 firewood:24 firestarter:1"
FAR = 9  # Steps from the middle of the village to its kitchen, or more.


def main(engine, saved):
    s, told = World(engine, HOME, PORT), {}
    x, y, z = settled(s, saved)
    try:
        morning(s, x, y, z)
        area = f"{x - 40},{y - 8},{z - 40} {x + 40},{y + 12},{z + 40}"
        chests = lambda: set(s.host(f"find {area} chest-"))  # noqa: E731

        def look(done):
            s.healthy()
            for p in s.host("people"):
                now = p["Now"]["activity"] or "", p["Now"]["lacking"] or ""
                if p["Kind"].endswith("pia") and told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    print(f"  {p['Name']}: {now[0]}" + (f" ({now[1]})" if now[1] else "") + f" {p['Pack'] or ''}", flush=True)
            return done()
        shared = wait(lambda: look(lambda: [c for c in put_up(s) if c in chests()]), 300, "a shared chest", 2)[0]

        # Level ground for a fire pit with four chests in a row behind it, away from every other chest and as near as possible.
        rows = s.host(f"lay {x},{z} 30 1")
        level = {(x - 30 + n, z - 30 + m): h for m, row in enumerate(rows) for n, h in enumerate(row)}
        stand = [tuple(map(int, c.split(",")))[::2] for c in chests()]
        free = [(a, b) for a, b in level if abs(a - x) + abs(b - z) >= FAR and all(level.get((a + n, b + m)) == level[a, b] is not None for n in range(-1, 9) for m in range(-1, 5))
                and all(abs(a + 3 - i) + abs(b + 1 - j) > 16 for i, j in stand)]
        a, b = min(free, key=lambda p: abs(p[0] - x) + abs(p[1] - z))
        h = level[a, b] + 1
        s.host(f"set game:air {a - 1},{h},{b - 1} {a + 8},{h},{b + 4}")
        s.host(f"set game:firepit-cold {a + 3},{h},{b} {a + 3},{h},{b}")
        row = [f"{a + n},{h},{b + 3}" for n in (0, 2, 4, 6)]
        for c in row:
            s.host(f"set game:chest-south {c} {c}")
        s.host(f"fill {row[1]} gear-rusty:3")
        s.host(f"fill {shared} {GOODS}")
        assert "claypot-blue-fired" in s.host("chest " + shared), s.host("chest " + shared)
        print(f"  A fire pit at {a + 3},{h},{b}, empty chests at {row[0]}, {row[2]} and {row[3]}, and the pot only in the shared chest at {shared}", flush=True)

        def within(what):
            return [c for c in row if any(what in code for code in s.host("chest " + c) or {})]
        pot = wait(lambda: look(lambda: within("claypot")), 600, "the pot in a chest beside the fire pit", 2)[0]
        assert pot != row[1], "The pot lies in the chest with something else in it."
        print(f"PASS the cook took the empty chest at {pot} and brought the pot there: {s.host('chest ' + pot)}", flush=True)
        meal = wait(lambda: look(lambda: within("meal") or within("cooked")), 600, "a meal", 2)[0]
        assert s.host("chest " + row[1]) == {"gear-rusty": 3}, s.host("chest " + row[1])
        print(f"PASS and cooked, and the meal stands at {meal}: {s.host('chest ' + meal)}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

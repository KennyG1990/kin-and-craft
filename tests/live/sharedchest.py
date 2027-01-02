"""In a founded village somebody breaks the chest for what all of them find (#909). They put up another one. Then seeds and a hoe lie only in there, and the farmer takes them from there for their field (#908).
In the end the server starts again without the founder, and they go on while only a guest is there (#892).

    python -B tests/live/sharedchest.py <engine folder> <saved world with village.json> [field|away]

With "field" nobody breaks the chest, and it begins with the seeds. With "away" only the last part comes: the founder leaves, and the server starts again.
"""
from pathlib import Path
import json
import re
import shutil
import sys

from newcomers import MIDDLE, World
from ownvillage import BUSY
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/sharedchest", 48260
SEEDS = "seeds-turnip:8 seeds-spelt:8"


def settled(s, saved):
    """The saved village comes into this world. Its middle."""
    saved = Path(saved)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(saved / part, s.data / part, dirs_exist_ok=True)
    return json.loads((saved / "village.json").read_text("utf-8"))["Middle"]


def morning(s, x, y, z):
    """The founder is there on a dry morning in May."""
    s.start()
    s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
    s.host(f"mode {FOUNDER} Survival")
    s.host("rain 0")
    s.do("time setmonth may", "")
    s.do("time set 9", "time set")
    s.do("time calendarspeedmul 0.5", "0.5")


def put_up(s):
    """Where the people put up chests by themselves, in order."""
    return [f"{int(a) + MIDDLE},{b},{int(c) + MIDDLE}" for a, b, c in re.findall(r"puts up another chest at (-?\d+), (-?\d+), (-?\d+)", s.text())]


def main(engine, saved, only=""):
    s, told = World(engine, HOME, PORT), {}
    x, y, z = settled(s, saved)
    try:
        morning(s, x, y, z)
        area = f"{x - 40},{y - 8},{z - 40} {x + 40},{y + 12},{z + 40}"
        chests = lambda: set(s.host(f"find {area} chest-"))  # noqa: E731
        put = lambda: put_up(s)  # noqa: E731

        def look(done):
            s.healthy()
            for p in s.host("people"):
                now = p["Now"]["activity"] or "", p["Now"]["lacking"] or ""
                if p["Kind"].endswith("mira") and told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    print(f"  {p['Name']}: {now[0]}" + (f" ({now[1]})" if now[1] else "") + f" {p['Pack'] or ''}", flush=True)
            return done()
        if only != "away":
            first = wait(lambda: look(lambda: [c for c in put() if c in chests()]), 300, "a shared chest", 2)[0]
            print(f"PASS they have put up a shared chest at {first}: {s.host('chest ' + first)}", flush=True)
            second = first
            if only != "field":
                s.host(f"set game:air {first} {first}")
                assert first not in chests()
                second = wait(lambda: look(lambda: [c for c in put()[1:] if c in chests()]), 600, "another shared chest", 2)[0]
                assert "the chest for what Dale finds is gone" in s.text()
                print(f"PASS it was broken, and they have put up another one at {second}", flush=True)

            # Two rows of beds near the chest of the farmer, who has neither seeds nor a hoe there.
            own = next(c for c in sorted(chests()) if "hoe-copper" in (s.host("chest " + c) or {}))
            for goods in ("hoe-", "seeds-"):
                for c in chests():
                    s.host(f"take {c} {goods}")
            i, _, j = map(int, own.split(","))
            level = {(a, b): s.host(f"lay {a},{b} 0 1")[0][0] for a in range(i - 9, i + 10) for b in range(j - 9, j - 1)}
            spots = [(a, b) for a, b in level if all(level.get((a + n, b + m)) == level[a, b] for n in range(5) for m in range(3))]
            a, b = min(spots, key=lambda p: abs(p[0] + 2 - i) + abs(p[1] + 1 - j))
            for m in (0, 2):
                s.host(f"dig {a},{level[a, b]},{b + m} {a + 4},{level[a, b]},{b + m}")
            beds = f"{a},{level[a, b] + 1},{b} {a + 4},{level[a, b] + 1},{b + 2}"
            s.host(f"set game:air {beds}")
            s.host(f"fill {second} {SEEDS} hoe-copper:1")
            assert "seeds-turnip" in s.host("chest " + second), s.host("chest " + second)
            print(f"  ten beds at {beds}, and seeds only in the shared chest at {second}", flush=True)

            def sown():
                assert not any("seeds" in lacks for _, lacks in told.values()), f"The farmer does not see the seeds: {told}"
                return len(s.host(f"cells {beds} crop-")) >= 8
            wait(lambda: look(sown), 900, "sown beds", 2)  # They may be at work on a house for some minutes.
            print(f"PASS the farmer has sown the field with seeds from the shared chest: {sorted(s.host(f'cells {beds} crop-').values())}", flush=True)

        s.do("time set 10", "time set")  # The founder says it, because nobody else may.
        s.stop()
        s.start()
        s.join("Wanderer", (x + 2, y + 1, z - 4), "suplayer")
        s.host("mode Wanderer Survival")
        doing = lambda: {p["Name"]: p["Now"]["activity"] or "" for p in s.host("people")}  # noqa: E731
        before = wait(doing, 120, "the people", 1)  # What they did when the world was saved counts for nothing.
        busy = wait(lambda: {n: a for n, a in doing().items() if BUSY.match(a) and a != before.get(n)}, 600, "somebody to go on", 2)
        print(f"PASS after a restart they go on while the founder is away: {busy}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

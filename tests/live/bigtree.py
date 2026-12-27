"""Live trial: a tree that is too big for one go is felled in several, and its timber gets home (#554).

    python -B tests/live/bigtree.py <folder with SocietySim.Cli.dll> <saved world> [minutes]

The saved world has a camp with a wood cutter that waits for wood, and only big trees are left near and far. Nobody gets an order.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT

HOME, PORT = ROOT / "run/bigtree", 48138


def main(engine, saved, minutes=45):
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
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 30},{z + 48}"

        def timber():
            """The logs that they have, in chests and in packs."""
            chests = sum(n for c in s.host(f"find {area} chest-") for k, n in s.host(f"chest {c}").items() if k.startswith("log-placed-"))
            return chests + sum(n for p in near(s, at, 200) for k, n in (p["Pack"] or {}).items() if "log-placed-" in k)

        def trunk(tree):
            a, b, c = tree
            return s.host(f"cells {a - 12},{b - 6},{c - 12} {a + 12},{b + 45},{c + 12} log-grown")

        began, told, tree, sizes, had, goes = time.monotonic(), {}, None, [], timber(), 0
        print("Logs at the start:", had, flush=True)
        while time.monotonic() - began < minutes * 60:
            clock = time.monotonic() - began
            for p in near(s, at, 200):
                now = p["Now"]["activity"] or ""
                if p["Now"]["trade"] == "Arborist" and told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    if re.search("tree|timber|axe", now):
                        print(f"  {clock:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                    if now.startswith("Felling"):
                        goes += 1
                    if tree is None and now.startswith("Felling"):
                        # The trunk beside them is the tree that they chose.
                        beside = s.host(f"cells {int(p['X']) - 2},{int(p['Y']) - 2},{int(p['Z']) - 2} {int(p['X']) + 2},{int(p['Y']) + 2},{int(p['Z']) + 2} log-grown")
                        if beside:
                            tree = tuple(int(n) for n in min(beside, key=lambda c: int(c.split(",")[1])).split(","))
                            sizes.append(len(trunk(tree)))
                            print(f"  {clock:5.0f} s  They begin with a tree of {sizes[0]} trunk blocks at {tree}", flush=True)
            if tree:
                left = len(trunk(tree))
                if left != sizes[-1]:
                    sizes.append(left)
                    print(f"  {clock:5.0f} s  {left} trunk blocks are left of it", flush=True)
                    if left > 0 and sizes[0] <= 32:
                        tree, sizes = None, []  # Something else stood beside a small one.
                if left == 0:
                    if sizes[0] > 32:
                        break
                    tree, sizes = None, []
            s.healthy()
            time.sleep(1.5)
        assert tree and sizes[0] > 32 and sizes[-1] == 0, ("No big tree was felled.", tree, sizes)
        time.sleep(90)  # The last load gets home.
        have = timber()
        assert len(sizes) > 2, ("The tree went in one go.", sizes)
        assert have - had >= .8 * sizes[0], ("Timber was lost.", had, have, sizes)
        print(f"PASS a tree of {sizes[0]} trunk blocks was felled in {len(sizes) - 1} goes, {sizes}. They had {had} logs before, and have {have} now", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(int(a) for a in sys.argv[3:4]))

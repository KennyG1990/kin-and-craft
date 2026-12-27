"""Live trial: a tree that is too big for one go is felled in several, and its timber gets home (#554).

    python -B tests/live/bigtree.py <folder with SocietySim.Cli.dll> <saved world> [big trees | giant] [minutes]

The saved world has a camp with a wood cutter that waits for wood, and only big trees are left near and far. Nobody gets an order.
With more than one big tree a board stands against the trunk of the biggest one, as if somebody had built there. Nobody may touch that
tree, not even its crown, until the board is gone.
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


def whole_tree(wood, start):
    """The trunk blocks that hang together with this one. Two trees that stand close are two trees."""
    wood, found, todo = set(wood), {start}, [start]
    while todo:
        a, b, c = todo.pop()
        near_ = ({(a + i, b + j, c + k) for i in (-1, 0, 1) for j in (-1, 0, 1) for k in (-1, 0, 1)} & wood) - found
        found |= near_
        todo += near_
    return found


def main(engine, saved, wanted=1, minutes=45):
    giant = wanted == "giant"  # Only the biggest tree around is left, and they have no wood.
    wanted = 1 if giant else wanted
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
            stands = {tuple(map(int, o.split(","))) for o in s.host(f"cells {a - 12},{b - 6},{c - 12} {a + 12},{b + 45},{c + 12} log-grown")}
            if tree not in parts:
                parts[tree] = whole_tree(stands, tree)
            return parts[tree] & stands

        parts = {}
        began, told, tree, sizes, felled, had, gone = time.monotonic(), {}, None, [], [], timber(), 0
        print("Logs at the start:", had, flush=True)
        board = home = None
        if wanted > 1:
            wood = [tuple(map(int, c.split(","))) for c in s.host(f"cells {x - 96},{y - 30},{z - 96} {x + 96},{y + 45},{z + 96} log-grown")]
            size = lambda c: sum(abs(o[0] - c[0]) <= 8 and abs(o[2] - c[2]) <= 8 for o in wood)  # noqa: E731
            stems = [c for c in wood if (c[0], c[1] - 1, c[2]) not in set(wood)]
            home = min((c for c in stems if size(c) > .9 * max(map(size, stems))), key=lambda c: c[1])
            sides = [(home[0] + a, home[1] + 1, home[2] + b) for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))]
            board = ",".join(map(str, next(c for c in sides if c not in wood)))
            s.host(f"set planks-maple-ud {board} {board}")
            whole = len(trunk(home))
            print(f"  A board stands at {board}, against a tree of {whole} trunk blocks", flush=True)
        if giant:
            wood = {tuple(map(int, c.split(","))) for c in s.host(f"cells {x - 96},{y - 30},{z - 96} {x + 96},{y + 45},{z + 96} log-grown")}
            trees, left = [], set(wood)
            while left:
                trees.append(whole_tree(left, next(iter(left))))
                left -= trees[-1]
            biggest = max((t for t in trees if max(max(abs(a - x), abs(c - z)) for a, _, c in t) < 88), key=len)
            print("  The biggest trees around:", sorted(((len(t), min(t, key=lambda o: o[1])) for t in trees), reverse=True)[:6], flush=True)
            a, c = min(o[0] for o in biggest) - 4, min(o[2] for o in biggest) - 4
            b, d = max(o[0] for o in biggest) + 4, max(o[2] for o in biggest) + 4
            for i, k, m, n in ((x - 96, z - 96, a - 1, z + 96), (b + 1, z - 96, x + 96, z + 96), (a, z - 96, b, c - 1), (a, d + 1, b, z + 96)):
                s.host(f"fell {i},{y - 30},{k} {m},{y + 45},{n}", 60)
            for chest in s.host(f"find {area} chest-"):
                s.host(f"take {chest} log-")
            had = timber()
            print(f"  Only a tree of {len(biggest)} trunk blocks is left, at {min(biggest, key=lambda o: o[1])}, and they have {had} logs", flush=True)
        while time.monotonic() - began < minutes * 60:
            clock = time.monotonic() - began
            for p in near(s, at, 200):
                now = p["Now"]["activity"] or ""
                if p["Now"]["trade"] == "Arborist" and told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    if re.search("tree|timber|axe", now):
                        print(f"  {clock:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                    if tree is None and now.startswith("Felling"):
                        # The trunk beside them is the tree that they chose.
                        beside = s.host(f"cells {int(p['X']) - 2},{int(p['Y']) - 2},{int(p['Z']) - 2} {int(p['X']) + 2},{int(p['Y']) + 2},{int(p['Z']) + 2} log-grown")
                        if beside:
                            tree = tuple(int(n) for n in min(beside, key=lambda c: int(c.split(",")[1])).split(","))
                            sizes.append(len(trunk(tree)))
                            print(f"  {clock:5.0f} s  They begin with a tree of {sizes[0]} trunk blocks at {tree}", flush=True)
                elif p["Now"]["trade"] == "Builder" and told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    if re.search("needs|roof|ridge|floor|Building|house", now):
                        stock = [s.host(f"chest {c}") for c in s.host(f"find {area} chest-")]
                        print(f"  {clock:5.0f} s  {p['Name']}: {now} {next((c for c in stock if any(k.startswith('planks-') for k in c)), '')}", flush=True)
            if tree:
                left = len(trunk(tree))
                if left != sizes[-1]:
                    sizes.append(left)
                    print(f"  {clock:5.0f} s  {left} trunk blocks are left of it", flush=True)
                    if left > 0 and sizes[0] <= 32:
                        tree, sizes = None, []  # Something else stood beside a small one.
                if left == 0:
                    if sizes[0] > 32:
                        felled.append(sizes)
                        if len(felled) == wanted:
                            break
                        quiet = time.monotonic() + 420
                        time.sleep(90)  # The last load gets home. With as much as that nobody would go for another tree, so it disappears.
                        gone += sum(int(s.host(f"take {c} log-")) for c in s.host(f"find {area} chest-"))
                    tree, sizes = None, []
            if board and felled and len(trunk(home)) != whole:
                raise AssertionError(f"They touched the tree with the board: {whole} trunk blocks, now {len(trunk(home))}")
            if board and felled and time.monotonic() > quiet:
                print(f"PASS nobody touched the tree with the board, for {time.monotonic() - quiet + 420:.0f} s after the other one was gone", flush=True)
                s.host(f"set air {board} {board}")
                board = None
            s.healthy()
            time.sleep(1.5)
        assert len(felled) == wanted, ("Not every big tree was felled.", felled, tree, sizes)
        time.sleep(90)  # The last load gets home.
        have = timber() + gone
        assert all(len(f) > 2 for f in felled), ("A tree went in one go.", felled)
        print(f"  The trunks after each go: {felled}. They had {had} logs before, and have {have} now", flush=True)
        # A house may have taken some of it in between, when they fell more than one.
        assert have - had >= (.8 if wanted == 1 else .4) * sum(f[0] for f in felled), "Timber was lost."
        print(f"PASS {len(felled)} big trees were felled, with {' and '.join(str(f[0]) for f in felled)} trunk blocks, and the timber got home", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(a if a == "giant" else int(a) for a in sys.argv[3:5]))

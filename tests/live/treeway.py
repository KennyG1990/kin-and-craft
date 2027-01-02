"""Live trial: why nobody goes to the trees outside a village (#910). Too far for the search, or no way at all?

    python -B tests/live/treeway.py <engine folder> <folder with the kept world of ownvillage.py>

A villager of the kept village is asked for the way to each tree that they found none to, once with as many places as the search looks at in the game, and then with ten times as many. It says
how long the way is, how many places they have seen, whether that is all they can reach, and how long the search takes. Then it shows what lies on each side of the trunk, from two blocks
below it to two above. Nothing is changed. About a minute.
"""
import json
from pathlib import Path
import shutil
import sys

from newcomers import MIDDLE, World
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/treeway", 48268
TREES = [(-217, 142, -159), (-235, 130, -154), (-228, 136, -147), (-240, 125, -167), (-242, 129, -169), (-238, 111, -323), (-243, 140, -159), (-245, 127, -173)]  # As the log shows them.
INGAME = 40000


def main(engine, folder):
    x, y, z = json.loads((Path(folder) / "village.json").read_text("utf-8"))["Middle"]
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(Path(folder) / part, s.data / part, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
        trees = [(a + MIDDLE, h, b + MIDDLE) for a, h, b in TREES]
        west, east = min(t[0] for t in trees) - 56, max(x, *(t[0] for t in trees)) + 56
        north, south = min(z, *(t[2] for t in trees)) - 56, max(t[2] for t in trees) + 56
        s.host(f"load {west},{north} {east},{south}", 240)
        who = wait(lambda: s.host("people"), 60, "the people", 1)[0]
        print(f"{who['Name']} stands at {who['Id']} {s.host('there ' + str(who['Id']))}", flush=True)
        at = [",".join(map(str, t)) for t in trees]
        print(f"all of them, {INGAME} places: {s.host(f'way {who['Id']} {INGAME} ' + ' '.join(at))}", flush=True)
        reached = 0
        for shown, tree in zip(TREES, at):
            few, many = (s.host(f"way {who['Id']} {n} {tree}", 120) for n in (INGAME, 10 * INGAME))
            reached += many["Steps"] is not None
            print(f"{shown}: {few} | {many}", flush=True)
        print(f"all of them, {10 * INGAME} places: {s.host(f'way {who['Id']} {10 * INGAME} ' + ' '.join(at), 120)}", flush=True)
        # What stands around each trunk, from the ground beside it up to the head of whoever would fell it.
        for shown, (a, h, b) in zip(TREES, trees):
            found = s.host(f"cells {a - 1},{h - 2},{b - 1} {a + 1},{h + 2},{b + 1}")
            for side, (i, j) in dict(north=(0, -1), east=(1, 0), south=(0, 1), west=(-1, 0)).items():
                print(f"{shown} {side}: " + ", ".join(str(found.get(f"{a + i},{h + up},{b + j}", "-")).removeprefix("game:") for up in range(-2, 3)), flush=True)
        print(f"PASS to {reached} of {len(trees)} trees there is a way", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

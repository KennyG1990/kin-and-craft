"""Live trial: a village that was founded in an earlier version goes on in this one, and its people act by themselves from then on (#892).

    python -B tests/live/oldvillage.py <engine folder> make <folder>    # with the earlier version: this file and ownvillage.py in its tests/live
    python -B tests/live/oldvillage.py <engine folder> <folder>         # with this version
    python -B tests/live/oldvillage.py <engine folder> beds <saved world of ownvillage.py>    # one without a note about the bed of the player

The earlier version founds a village, puts up the hut of the player, and hires two builders, a wood cutter and a cook. Two of them sleep in the hut. Then its world is kept. This version opens
it: everybody has the same bed, workplace and trade as before, the chest that the player keeps for themselves holds the same, and they begin to act by themselves.

With "beds" there is one more bed in the hut where two of them live, as the player has one there who lives with them (#918). Nobody takes it, although some of them sleep outside. When the founder
has been there on three more days and has never slept, somebody moves in.
"""
import json
from pathlib import Path
import shutil
import sys
import time

from newcomers import World
from ownvillage import BUSY, MIDDLE, PEOPLE, begin
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/oldvillage", 48228
HIRED = (0, 1, 2, 5)


def known(s):
    """What must be the same afterwards."""
    return {p["Name"]: (p["Village"], p["Home"], p["Now"]["trade"], p["Now"]["duty"]) for p in s.host("people")}


def make(engine, folder):
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    try:
        s.start()
        middle, beds, (private, mine), _, hire = begin(s)
        for n in HIRED:
            hire(*PEOPLE[n], beds[n])
        time.sleep(20)
        places = s.do("villagepact workplace", "")
        kept = dict(Middle=middle, Private=private, Mine=mine, People=known(s), Places=places, Chest=s.host("chest " + spot(private)))
    finally:
        s.stop()
    folder = Path(folder)
    folder.mkdir(parents=True)
    for part in ("Saves", "ModData"):
        shutil.copytree(s.data / part, folder / part)
    (folder / "before.json").write_text(json.dumps(kept), "utf-8")
    print(f"PASS the world of the earlier version is kept, with {len(kept['People'])} people", flush=True)


def go(engine, folder):
    before = json.loads((Path(folder) / "before.json").read_text("utf-8"))
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(Path(folder) / part, s.data / part, dirs_exist_ok=True)
    try:
        s.start()
        x, y, z = before["Middle"]
        s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")
        s.do("time calendarspeedmul 0.5", "0.5")
        now = wait(lambda: known(s) if len(s.host("people")) == len(before["People"]) else None, 90, "everybody", 1)
        assert {k: list(v) for k, v in now.items()} == before["People"], (before["People"], now)
        assert s.do("villagepact workplace", "") == before["Places"]
        print(f"PASS all {len(now)} people live and work where they did", flush=True)
        who, seen = s.host("people")[0]["Id"], set()

        def busy():
            for p in s.host("people"):
                doing = p["Now"]["activity"] or ""
                if doing not in seen and BUSY.match(doing):
                    seen.add(doing)
                    print(f"  {p['Name']}: {doing}", flush=True)
            s.healthy()
            return s.host(f"estate {FOUNDER} {who} {{}}")["Reply"]["Places"]
        places = wait(busy, 1500, "the first building of their own", 4)
        print(f"PASS they build by themselves: {[p['Plan'] for p in places]}", flush=True)
        assert s.host("chest " + spot(before["Private"])) == before["Chest"], "Somebody was at the player's own chest."
        print("PASS the player's own chest is untouched", flush=True)
        x, y, z = before["Mine"]
        assert all(p["Home"] != f"{x - MIDDLE}, {y}, {z - MIDDLE}" for p in s.host("people")), "Somebody moved into the player's own bed."
        print("PASS nobody moved into the player's own bed", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


def beds(engine, folder):
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(Path(folder) / part, s.data / part, dirs_exist_ok=True)
    x, y, z = json.loads((Path(folder) / "village.json").read_text("utf-8"))["Middle"]
    homes = lambda: {p["Name"]: p["Home"] for p in s.host("people")}  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")
        first = wait(lambda: homes() if len(homes()) == len(PEOPLE) else None, 90, "everybody", 1)
        at = {who: tuple(int(n) for n in home.split(",")) for who, home in first.items()}
        # The hut of ownvillage.py is seven wide from x + 9 on. Two of its beds are at 2 and 4, and at 5 there is room beside the wall.
        hut = [(i + MIDDLE, h, j + MIDDLE) for i, h, j in at.values() if i + MIDDLE in (x + 11, x + 13) and j + MIDDLE == z - 1]
        assert len(hut) == 2, (hut, first)
        roof = lambda i, h, j: s.host(f"roofed {i},{h},{j}")[0][3] > h + 1  # noqa: E731
        outside = [who for who, (i, h, j) in at.items() if not roof(i + MIDDLE, h, j + MIDDLE)]
        assert outside, "Nobody sleeps outside, so this shows nothing."
        i, h, j = x + 14, hut[0][1], z - 1
        s.host(f"set game:bed-wood-head-south {i},{h},{j} {i},{h},{j}")
        s.host(f"set game:bed-wood-feet-south {i},{h},{j + 1} {i},{h},{j + 1}")
        spare = f"{i - MIDDLE}, {h}, {j - MIDDLE}"
        print(f"  {', '.join(outside)} sleep outside, and there is a free bed at {spare}", flush=True)
        until = time.time() + 60
        while time.time() < until:
            assert spare not in homes().values(), "Somebody took the bed that may be the player's."
            s.healthy()
            time.sleep(2)
        print("PASS nobody takes the free bed in the house where some of them live", flush=True)
        for _ in range(3):
            assert spare not in homes().values(), "Somebody took the bed that may be the player's too early."
            s.do("time add 1 days", "")
            time.sleep(4)
        who = wait(lambda: next((n for n, home in homes().items() if home == spare), None), 150, "somebody who moves in", 2)
        assert who in outside, (who, outside)
        print(f"PASS {who} moves in after three more days", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    engine = Path(sys.argv[1]).resolve()
    make(engine, sys.argv[3]) if sys.argv[2] == "make" else beds(engine, sys.argv[3]) if sys.argv[2] == "beds" else go(engine, sys.argv[2])

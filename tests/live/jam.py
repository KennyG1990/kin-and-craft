"""#670: two who stand side by side against a shut door get through it, one after the other.

    python -B tests/live/jam.py <engine folder> <saved world with a house> [times]

Whoever waits right at the door has a shoulder in the doorway, and the one whose turn it is waits until nobody is in it. The trial puts two of them there again and again, at every door of the village that
has room on both sides, and looks how long it takes until both are through.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/jam", 48186
SOON = 15


def main(engine, saved, times=10):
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
        s.do("time set 9", "time set")
        at, _ = max(camps(s), key=lambda c: "people" in c[1])
        visit(s, at)
        settled(s, at)
        s.host("peace")
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        doors = sorted(s.host(f"cells {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} door-"))
        assert doors, "There is no door in this village."
        took, stuck, turn, said = [], [], 0, [""]

        def begin():
            nonlocal turn
            s.host(f"calm {x},{z} 100")
            s.healthy()
            turn += 1
            door = doors[turn % len(doors)]
            told = s.host(f"jam {door}")
            if isinstance(told, dict):
                return door, told
            if told.startswith("no room") and door in doors and len(doors) > 1:
                doors.remove(door)
                print("  " + told, flush=True)
            said[0] = told
            return None
        while len(took) + len(stuck) < times:
            door, told = wait(begin, 900, "two who have nothing to do, and a door with room on both sides", 1)
            cx, _, cz = map(int, door.split(","))
            dx, dz = {"north": (0, -1), "south": (0, 1), "east": (1, 0), "west": (-1, 0)}[told["Way"]]
            began, through, says = time.monotonic(), {}, {}
            while time.monotonic() - began < SOON and len(through) < 2:
                for p in near(s, at):
                    if p["Id"] in told["Who"] and p["Id"] not in through:
                        says[p["Name"]] = p["Now"]["activity"]
                        if (p["X"] - cx - .5) * dx + (p["Z"] - cz - .5) * dz > .5:
                            through[p["Id"]] = round(time.monotonic() - began, 1)
                time.sleep(.3)
            if len(through) == 2:
                took.append(max(through.values()))
                print(f"  {door}: both are through after {max(through.values())} s", flush=True)
            else:
                stuck.append(door)
                print(f"  {door}: {len(through)} of them got through within {SOON} s. {says}", flush=True)
            time.sleep(3)
        assert not stuck, f"{len(stuck)} of {times} times they stood in each other's way: {stuck}"
        print(f"PASS {len(took)} times two stood against a shut door, at {len(doors)} doors, and both got through, after {max(took)} s at the latest", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *map(int, sys.argv[3:]))

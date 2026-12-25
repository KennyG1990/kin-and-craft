"""Live trial: people walk straight across open ground (#363).

    python -B tests/live/straight.py <folder with SocietySim.Cli.dll> <saved world> [seconds]

The saved world has a camp. Nobody gives an order. The server notes ten times a second where everybody is, and the trial counts how
often somebody on the way turns by more than 45 degrees, how far they walk for how far they get, and how fast they are.
"""
import json
import math
import re
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT

HOME, PORT = ROOT / "run/straight", 47876


def outdoors(s, at, track):
    """Only what they walked out of doors. In a house they go around the table, and through one door after the other."""
    x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
    walls = {(int(c.split(",")[0]), int(c.split(",")[2])) for c in s.host(f"cells {x - 48},{y - 8},{z - 48} {x + 48},{y + 16},{z + 48} (slantedroofing|planks|door|cobble)")}
    near = {(a + i, b + j) for a, b in walls for i in (-1, 0, 1) for j in (-1, 0, 1)}
    out = {}
    for name, points in track.items():
        part = 0
        for p in points:
            if (math.floor(p[1]), math.floor(p[2])) in near:
                part += 1
            else:
                out.setdefault((name, part), []).append(p)
    return out


def measure(track):
    """Of every stretch that somebody walked without a stop: turns, blocks walked, blocks they got, seconds."""
    turns = walked = got = seconds = 0
    for points in track.values():
        legs, leg = [], []
        for a, b in zip(points, points[1:]):
            if math.dist(a[1:], b[1:]) > .05 and b[0] - a[0] < .5:
                leg = (leg or [a]) + [b]
            else:
                legs.append(leg)
                leg = []
        for leg in legs + [leg]:
            if len(leg) < 4 or math.dist(leg[0][1:], leg[-1][1:]) < 4:
                continue
            marks = [leg[0]]  # Half a block or more apart, or a small sway would count.
            for p in leg:
                if math.dist(marks[-1][1:], p[1:]) >= .6:
                    marks.append(p)
            ways = [math.atan2(b[2] - a[2], b[1] - a[1]) for a, b in zip(marks, marks[1:])]
            turns += sum(abs((w - v + math.pi) % (2 * math.pi) - math.pi) > math.radians(45) for v, w in zip(ways, ways[1:]))
            walked += sum(math.dist(a[1:], b[1:]) for a, b in zip(leg, leg[1:]))
            got += math.dist(leg[0][1:], leg[-1][1:])
            seconds += leg[-1][0] - leg[0][0]
    return dict(turns_in_10_blocks=round(10 * turns / max(1, walked), 2), walked=round(walked), detour=round(walked / max(1, got), 3), speed=round(walked / max(1, seconds), 2))


def main(engine, saved, seconds=150):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        began, track, missed, doing = time.monotonic(), {}, 0, {}
        s.host("trace")
        while time.monotonic() - began < seconds:
            time.sleep(5)
            for name, points in s.host("trace").items():
                track.setdefault(name, []).extend(points)
            for p in near(s, at):
                what = p["Now"]["activity"] or ""
                if doing.get(p["Name"]) != what:
                    doing[p["Name"]] = what
                    missed += "No route" in what or "Trying again" in what
        looks = sum(len(t) for t in track.values()) / max(1, len(track)) / seconds
        paths = re.findall(r"The paths of the village have (\d+) blocks", (s.data / "Logs/server-debug.log").read_text("utf-8-sig", errors="replace"))
        result = measure(outdoors(s, at, track)) | dict(paths=paths[-1:], people=len(track), misses=missed, looks=round(looks, 1))
        (HOME / "report.json").write_text(json.dumps(dict(result=result, track=track)), "utf-8")
        print("Measured:", result, flush=True)
        s.healthy()
        assert result["walked"] > 100, "Hardly anybody walked."
        assert result["turns_in_10_blocks"] < .8 and result["detour"] < 1.3, result
        print(f"PASS they walk straight: {result}", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *map(int, sys.argv[3:4]))

"""Live trial: nobody runs around a point on their way, or twitches at it, also on a busy server (#632).

    python -B tests/live/circling.py <folder with SocietySim.Cli.dll> <saved world> [minutes] [count]

The saved world has a camp with some houses. The server takes longer for each of its steps, as one does with many players. It rains and
stops again every forty seconds, so everybody walks a lot. Everybody is watched ten times a second. With "count" the trial only counts,
for a comparison with the code from before.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from rounds import circles
from server import FOUNDER, ROOT

HOME, PORT = ROOT / "run/circling", 48130


def main(engine, saved, minutes=8, count=False):
    s = Wild(engine, HOME, PORT + (4 if count else 0))
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        began, rings, track, walked, last, rains = time.monotonic(), [], {}, {}, {}, None
        s.host("trace")
        s.host("twitches")
        twitches = {}
        for slow in (0, 80):
            s.host(f"slow {slow}")
            until, before = time.monotonic() + minutes * 30, sum(walked.values())
            while time.monotonic() < until:
                if (wet := int(time.monotonic() - began) // 40 % 2) != rains:
                    s.host(f"rain {wet}")
                    rains = wet
                told = {p["Name"]: p["Now"]["activity"] for p in near(s, at, 120)}
                for name, new in s.host("trace").items():
                    for t, x, z in new:
                        if name in last:
                            step = ((x - last[name][0]) ** 2 + (z - last[name][1]) ** 2) ** .5
                            walked[name] = walked.get(name, 0) + (step if step < 3 else 0)
                        last[name] = (x, z)
                    old = track.setdefault(name, [])
                    old.extend(new)
                    if found := circles(old):
                        print(f"  {time.monotonic() - began:5.0f} s  {name} runs in a circle: {found[0]}, {told.get(name)}, {slow} ms more for each step", flush=True)
                        rings.append((name, slow, told.get(name), *found[0]))
                        old.clear()
                    track[name] = old[-120:]
                s.healthy()
                time.sleep(.5)
            twitches[slow] = round(100 * sum(s.host("twitches").values()) / max(1, sum(walked.values()) - before), 1)
            print(f"  With {slow} ms more for each step they turned away and back {twitches[slow]} times on 100 blocks", flush=True)
        far = round(sum(walked.values()))
        assert far > 300, ("They hardly walked, so this shows nothing.", walked)
        if not count:
            assert not rings, ("Somebody ran in circles.", len(rings), far)
            assert max(twitches.values()) < 5, ("They twitch.", twitches)
        print(f"PASS {len(walked)} people walked {far} blocks and ran in a circle {len(rings)} times", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(int(a) for a in sys.argv[3:4]), count="count" in sys.argv)

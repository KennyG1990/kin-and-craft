"""Live trial: the more beds stand empty in a camp, the sooner somebody new comes (#438).

    python -B tests/live/sooner.py <folder with SocietySim.Cli.dll> <saved world>

The saved world has a camp of five with six beds, and everything for the next house lies in its chests. They build it, and then more
beds stand empty than there are people on the way. From then on the trial measures the hours from one newcomer to the next.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/sooner", 47922


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]

        def beds():
            """Those under a roof. The first ones of a camp lie under the sky."""
            stands = {tuple(int(n) for n in k.split(",")): v for k, v in s.host(f"cells {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} bed-.*-head-|slantedroofing").items()}
            roofs = {(a, c, b) for (a, b, c), v in stands.items() if v.startswith("slanted")}
            return sum(1 for (a, b, c), v in stands.items() if v.startswith("bed-") and any((a, c, b + up) in roofs for up in range(2, 9)))
        hour = lambda: float(s.host("hour"))
        came = lambda: len(re.findall(r"Village: .+ comes to .+ steps away", s.text()))
        print(f"{len(near(s, at))} people, {beds()} beds", flush=True)
        # Until as many beds stand empty as it takes to see the difference.
        wait(lambda: beds() - len(near(s, at)) >= 3, 2400, "three beds more than people", 5)
        s.do("time calendarspeedmul 2", "")
        s.do("time set 6", "")  # A morning. Nobody walks at night.
        gaps, last, seen = [], hour(), came()
        for n in range(2):
            spare = beds() - len(near(s, at))
            wait(lambda: came() > seen, 1500, "the next one to come", 2)
            seen = came()
            now = hour()
            gaps.append((spare, now - last))
            print(f"  With {spare} beds empty the next one came after {now - last:.1f} hours, at {now % 24:.1f} o'clock", flush=True)
            wait(lambda: beds() - len(near(s, at)) < spare or came() > seen, 300, "them to live there", 2)
            last = hour()
        s.healthy()
        # A day divided by the empty beds, and the night in between, in which nobody walks.
        for spare, hours in gaps:
            assert hours <= 24 / min(spare, 4) + 11.5 and (spare < 3 or hours < 13), gaps
        print(f"PASS the next two came after {gaps[0][1]:.1f} and {gaps[1][1]:.1f} hours", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

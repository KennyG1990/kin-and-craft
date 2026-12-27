"""Replay the Duckcrest section 11 obstructed walk (#708) from a copy of the failed save.

    python -B tests/live/wallfront.py <engine folder> <gatehouse/data>
"""
from pathlib import Path
import shutil
import sys
import time
from uuid import uuid4

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait


def main(engine, source):
    home = ROOT / "run" / ("wallfront-" + uuid4().hex[:10])
    print("Replay in", home)
    s = Wild(engine, home, 48218)
    for folder in ("Saves", "ModData", "ModConfig"):
        shutil.copytree(source / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        at, name = camps(s)[0]
        assert at == (321, 118, -561) and "Duckcrest" in name, (at, name)
        visit(s, at)
        settled(s, at)
        for option in ("peace", "rain 0", "protects 2", "forest 1000"):
            s.host(option)
        start = time.monotonic()

        def progresses():
            s.host("calm 512321,511439 100")
            arne = next(p for p in near(s, at) if p["Name"] == "Arne")
            print(round(time.monotonic() - start), arne["Now"]["activity"])
            s.healthy()
            return "Duckcrest begins piece 12 of 59" in s.text()

        wait(progresses, 240, "the next section of the wall", 3)
        assert "build completed" in s.text() and "deposit completed" in s.text()
        print("PASS the builder completed the interrupted order and section 12 began")
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())

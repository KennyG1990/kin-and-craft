"""#710. An independent camp builds in a Creative world with its builder's pack empty.

    python -B tests/live/creativecamp.py <engine folder>
"""
import json
from pathlib import Path
import sys
import time
from uuid import uuid4

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait


def main(engine):
    home = ROOT / "run" / ("creative-camp-" + uuid4().hex[:10])
    print("Trial in", home)
    s = Wild(engine, home, 48312)
    config = s.data / "serverconfig.json"
    data = json.loads(config.read_text("utf-8-sig"))
    data["WorldConfig"].update(PlayStyle="creativebuilding", PlayStyleLangCode="creativebuilding")
    config.write_text(json.dumps(data), "utf-8")
    (s.data / "ModConfig").mkdir(exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages":1,"Newcomers":false}', "utf-8")
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        at, _ = wait(lambda: (camps(s) or [None])[0], 250, "a camp", 4)
        visit(s, at)
        settled(s, at)
        x, y, z = at[0] + MIDDLE, at[1], at[2] + MIDDLE
        area = f"{x-41},{y-14},{z-41} {x+41},{y+18},{z+41}"

        def placed():
            return set(s.host(f"cells {area} planks-|cobblestone-|slantedroofing|log-placed-|glass-"))

        before = placed()
        start = time.monotonic()

        def building():
            s.healthy()
            builder = next((p for p in near(s, at) if p["Now"]["trade"] == "Builder"), None)
            if not builder or builder["Now"]["activity"] != "Building the house":
                return False
            # Excavated soil may be in the pack, even in Creative.
            supplies = {k: v for k, v in (builder["Pack"] or {}).items()
                        if not k.startswith(("soil-", "forestfloor", "gravel-"))}
            assert not supplies, supplies
            return len(placed() - before) >= 3

        wait(building, 320, "a builder to place three blocks without carrying supplies", 3)
        print(f"PASS an independent Creative camp placed house blocks after {time.monotonic()-start:.0f} s")
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

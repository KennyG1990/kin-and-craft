"""#720. One exhausted bed must not strand a farmer or generate surplus seed.

    python -B tests/live/fieldbeds.py <engine folder>
"""
import json
from pathlib import Path
import sys
import time
from uuid import uuid4

from server import FOUNDER, ROOT, STAND, Server, hire, wait


def main(engine):
    s = Server(engine, ROOT / "run" / ("remaining-field-" + uuid4().hex[:10]), 48488)
    print("Trial in", s.home, flush=True)
    # The field and its November climate from the stable editor regression world.
    config = s.data / "serverconfig.json"
    settings = json.loads(config.read_text("utf-8-sig"))
    settings["WorldConfig"]["Seed"] = "1813405080"
    config.write_text(json.dumps(settings), "utf-8")
    try:
        s.start()
        s.join(FOUNDER, STAND, "admin")
        s.do("time setmonth nov", "time set")
        s.do("time set 10", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("wgen pos climate", "Temperature")
        s.host("rain 0")
        s.host("peace")
        s.host(f"mode {FOUNDER} Survival")
        # A raw farmland block has zero nutrients. The other beds are dug from medium soil.
        spent = "512059,2,512028"
        s.host(f"set farmland-dry-verylow {spent} {spent}")
        for z in (512027, 512029):
            s.host(f"dig 512060,2,{z} 512064,2,{z}")
        worker = hire(s, "kinandcraft:resident-mira", "farmer stay", "Farming", "chest")
        target = {f"{x},3,{z}" for x in range(512060, 512065) for z in (512027, 512029)}

        def check():
            s.healthy()
            planted = s.host("cells 512059,3,512027 512064,3,512029 crop-")
            status = next(p["Now"] for p in s.host("people") if p["Id"] == worker)
            print(len(planted), status["activity"], status.get("lacking"), flush=True)
            assert set(planted) <= target, planted
            assert not s.host("chest 512060,3,512026"), "Unexpected output in the empty seed chest"
            return set(planted)

        wait(lambda: check() == set() and any(p["Id"] == worker and "seed" in (p["Now"].get("lacking") or "")
                                              for p in s.host("people")), 90, "Survival to ask for seed", 3)
        assert s.host(f"mode {FOUNDER} Creative") == "Creative"
        wait(lambda: check() == target, 240, "all ten viable beds sown", 4)
        time.sleep(35)  # Include the return trip and another planning cycle.
        assert check() == target
        print("PASS 10 crops, exhausted bed skipped, no stored seeds")
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

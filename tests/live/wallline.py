"""Where the wall of a community would go (#524), in one saved world after the other. About a minute each.

    python -B tests/live/wallline.py <folder with SocietySim.Cli.dll> <saved world>...
"""
from pathlib import Path
import re
import shutil
import sys

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT

if __name__ == "__main__":
    engine, bad = Path(sys.argv[1]).resolve(), 0
    for saved in sys.argv[2:]:
        s = Wild(engine, ROOT / "run/wallline", 48038)
        (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
        (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
        for folder in ("Saves", "ModData"):
            shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
        try:
            s.start()
            s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
            s.host(f"mode {FOUNDER} Spectator")
            s.do("time set 9", "time set")
            for at, says in camps(s):
                if not re.search(r"[1-9]\d* people", says):
                    continue
                visit(s, at)
                settled(s, at)
                s.host("peace")
                name = says.split(",")[0]
                if at == max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]:
                    (ROOT / "run/lands").mkdir(parents=True, exist_ok=True)
                    (ROOT / "run/lands").mkdir(parents=True, exist_ok=True)
                    print("  lands", s.host(f"land {ROOT / 'run/lands' / (Path(saved).name + '.json')}", 60), flush=True)
                answer = s.host("line", 60)[name]
                assert isinstance(answer, int) and answer > 4, f"{name} has no line for a wall, because {answer}"
                print(f"PASS {Path(saved).name}: the wall of {name} takes {answer} pieces of work. They are {sorted(p['Now']['trade'] or '' for p in near(s, at))}", flush=True)
        except Exception as e:  # The next world can still tell something.
            bad += 1
            print(f"{Path(saved).name}: {type(e).__name__} {str(e)[:300]}", flush=True)
        finally:
            s.stop()
    sys.exit(bad > 0)

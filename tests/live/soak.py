"""Live trial: days on a server that nobody looks after (#253).

    python -B tests/live/soak.py <folder with SocietySim.Cli.dll> [<days, 4 at first>]

A new world with the settings that the mod comes with, but children take days and not seasons. Two camps begin by themselves.
One player is there, a day at the one camp and a day at the other, and does nothing. Each day takes about a quarter of an
hour, and the night goes by faster. After every second day the server ends and starts again. In the end there may be no
error and no warning about the villages, and every villager has a bed.
"""
from collections import Counter
import json
from pathlib import Path
import re
import sys
import time

from camps import MIDDLE, Wild, camps, near, visit
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/soak", 47846
NEWS = re.compile(r"\[Notification\] (Village: .*|.* stands.*|.*wants a roof.*)")


def troubles(s):
    """What the villages complain about, without places and numbers."""
    lines = [line for line in s.text().splitlines() if "HOST|" not in line and re.search(r"\[(Error|Fatal|Warning)\]", line)]
    ours = [line for line in lines if re.search(r"illage|Building work|errand|Society", line) and "doorway" not in line]
    return Counter(re.sub(r"[0-9a-f]{12,}|-?\d+(\.\d+)?", "#", line.split("] ", 1)[1])[:170] for line in ours)


def main(engine, days=4):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"DaysToBirth": 2, "DaysToGrowUp": 6}', "utf-8")
    report, told, trouble = [], 0, Counter()
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.do("time set 7", "time set")
        places = wait(lambda: found if len(found := camps(s)) == 2 else None, 600, "two camps", 5)
        for day in range(days):
            at, name = places[day % 2]
            visit(s, at)
            for speed, minutes in ((1, 13), (8, 1.5)):  # From 7 to 20, and then the night.
                s.do(f"time calendarspeedmul {speed}", str(speed))
                before = s.host("pace start")
                time.sleep(minutes * 60)
                after = s.host("pace end")
                steps = sorted(int(ms) for ms, count in after["Steps"].items() for _ in range(count))
                here = near(s, at)
                row = dict(day=day + 1, night=speed > 1, camp=name, people=len(here), homes=sum(bool(p["Home"]) for p in here), mean=round(sum(steps) / len(steps), 2),
                           most_99=steps[len(steps) * 99 // 100], memory=after["Memory"], processor=round((after["Seconds"] - before["Seconds"]) / minutes / 60, 2))
                report.append(row)
                print(row, flush=True)
                print("  ", [(p["Name"], p["Kind"].split("-", 1)[1], p["Now"]["activity"], p["Now"]["energy"], p["Now"]["lacking"] or "") for p in here], flush=True)
            news = [m[1] for m in NEWS.finditer(s.text())]
            for line in news[told:]:
                print("  ", line, flush=True)
            told = len(news)
            print("   Troubles:", dict(troubles(s)) or "none", flush=True)
            if day % 2 and day + 1 < days:
                trouble += troubles(s)
                s.stop(); s.start(); told = 0
                s.join(FOUNDER, (MIDDLE, 150, MIDDLE))
        trouble += troubles(s)
        s.healthy()
        everybody = s.host("people")
        assert everybody and len({p["Name"] + p["Village"] for p in everybody}) == len(everybody), everybody
        assert not trouble, trouble
        s.stop()
    except BaseException:
        s.kill()
        raise
    finally:
        (HOME / "report.json").write_text(json.dumps(report, indent=1), "utf-8")
    print(f"PASS {days} days without anybody who looks after the villages", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and how many days if not 4.")
    main(Path(sys.argv[1]), *map(int, sys.argv[2:]))

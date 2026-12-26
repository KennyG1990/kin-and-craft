"""Live trial: days on a server that nobody looks after (#253).

    python -B tests/live/soak.py <folder with SocietySim.Cli.dll> [<days, 4 at first>]

A new world with the settings that the mod comes with, but children take days and not seasons. Two camps begin by themselves.
One player is there, a day at the one camp and a day at the other, and does nothing. Each day takes about a quarter of an
hour, and the night goes by faster. After every second day the server ends and starts again. In the end there may be no
error and no warning about the villages, and nobody who was awake for most of a day may have done nothing all day (#422).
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
IDLE = re.compile("Resting|Strolling|Greeting|Approaching|Crossing|Visiting|Waiting|Awake|Seeking shelter|Trying again|No authorized|This village|There is no|The firepit|Walking back|I |Delivered|Stored|Fetched")
ASLEEP = re.compile("Sleeping|Walking to bed")
NEWS = re.compile(r"\[Notification\] (Village: .*|.* stands.*|.*wants a roof.*)")


def troubles(s):
    """What the villages complain about, without places and numbers."""
    lines = [line for line in s.text().splitlines() if "HOST|" not in line and re.search(r"\[(Error|Fatal|Warning)\]", line)]
    ours = [line for line in lines if re.search(r"illage|Building work|errand|Society", line) and "doorway" not in line]
    return Counter(re.sub(r"[0-9a-f]{12,}|-?\d+(\.\d+)?", "#", line.split("] ", 1)[1])[:170] for line in ours)


def settled(s):
    """The same, without what comes from a computer that stood still for a while. Healthy has said so already."""
    return Counter({line: n for line, n in troubles(s).items() if not (s.stalled and re.search("Receipt unavailable|Decision cancelled", line))})


def share(s, at, minutes):
    """Looks at everybody for that long. How many minutes each grown one was awake, and which part of it they worked."""
    ends, last, awake, work = time.monotonic() + minutes * 60, time.monotonic(), Counter(), Counter()
    while time.monotonic() < ends:
        time.sleep(3)
        now, past = time.monotonic(), last
        last = now
        for p in near(s, at):
            says = p["Now"]["activity"] or ""
            if not p["Now"]["trade"] or ASLEEP.match(says):  # Children have none.
                continue
            awake[p["Name"]] += (now - past) / 60
            work[p["Name"]] += 0 if IDLE.match(says) else (now - past) / 60
    return {who: (round(long, 1), round(100 * work[who] / long)) for who, long in awake.items()}


def main(engine, days=4):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"DaysToBirth": 2, "DaysToGrowUp": 6}', "utf-8")
    report, told, trouble, lazy, brought = [], 0, Counter(), [], set()
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")  # Otherwise they stand where somebody wants to build.
        s.do("time set 7", "time set")
        places = wait(lambda: found if len(found := camps(s)) == 2 else None, 600, "two camps", 5)
        for day in range(days):
            at, name = places[day % 2]
            visit(s, at)
            for speed, minutes in ((1, 13), (8, 1.5)):  # From 7 to 20, and then the night.
                s.do(f"time calendarspeedmul {speed}", str(speed))
                before = s.host("pace start")
                busy = {} if speed > 1 else share(s, at, minutes)
                if speed > 1:
                    time.sleep(minutes * 60)
                after = s.host("pace end")
                steps = sorted(int(ms) for ms, count in after["Steps"].items() for _ in range(count))
                here = near(s, at)
                row = dict(day=day + 1, night=speed > 1, camp=name, people=len(here), homes=sum(bool(p["Home"]) for p in here), mean=round(sum(steps) / len(steps), 2),
                           most_99=steps[len(steps) * 99 // 100], memory=after["Memory"], processor=round((after["Seconds"] - before["Seconds"]) / minutes / 60, 2))
                report.append(row)
                print(row, flush=True)
                if busy:
                    print("   Minutes awake, and % of them at work:", busy, flush=True)
                    lazy += [(day + 1, name, who, *of) for who, of in busy.items() if of[0] > 8 and of[1] < 5]
                print("  ", [(p["Name"], p["Kind"].split("-", 1)[1], p["Now"]["activity"], p["Now"]["energy"], p["Now"]["lacking"] or "") for p in here], flush=True)
            news = [m[1] for m in NEWS.finditer(s.text())]
            for line in news[told:]:
                print("  ", line, flush=True)
            told = len(news)
            brought |= {line for line in news if "they brought" in line}
            print("   Troubles:", dict(troubles(s)) or "none", flush=True)
            if day % 2 and day + 1 < days:
                s.healthy()
                trouble += settled(s)
                s.stop(); s.start(); told = 0
                s.join(FOUNDER, (MIDDLE, 150, MIDDLE))
                s.host(f"mode {FOUNDER} Spectator")
        s.healthy()
        trouble += settled(s)
        everybody = s.host("people")
        assert everybody and len({p["Name"] + p["Village"] for p in everybody}) == len(everybody), everybody
        assert not trouble, trouble
        odd = [line for line in brought if re.search("coral|aged", line)]  # #518. They bring what the land there gives.
        assert not odd, odd
        print(f"PASS {len(brought)} camps brought", sorted({w for line in brought for w in re.findall(r"cobblestone-[a-z]+|planks-[a-z]+", line)}), flush=True)
        assert not lazy, lazy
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

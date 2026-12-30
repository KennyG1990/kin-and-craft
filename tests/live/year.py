"""#529: a whole year of a community that nobody helps, a piece at a time.

    python -B tests/live/year.py <engine folder> <folder of the world> [<minutes> [<how many times as fast>]]
    python -B tests/live/year.py check

It goes on from the world in that folder for so many minutes, 25 without a number, with a clock that runs four times as fast. Then
it puts the world back there, and the next call goes on where this one has ended. year.json in that folder counts the hours.

Nobody gives them anything, and the weather, the monsters and the newcomers are those of every world. A piece passes when the server
had no error, somebody still lives there, nobody did nothing for a whole day, and nobody wanted the same thing for a whole day. For
each of these it says what they were missing and what lay in the chests, so that everybody can see whether it was there. When the
hours make a year, the last piece says so.
"""
from collections import Counter, defaultdict
from pathlib import Path
import json
import re
import shutil
import sys
import time

IDLE = re.compile("Resting|Strolling|Greeting|Approaching|Crossing|Visiting|Waiting|Watching|Chatting|Sitting|Awake|Trying again|No authorized|This village|There is no|I |$")
ASLEEP = re.compile("Sleeping|Walking to bed")
INSIDE = re.compile("Seeking shelter|Sheltering")  # From a storm or a monster. That is no work, and no fault either.
AWAKE, WANTS = 8, 10  # Hours of a day. Whoever was awake for less is not judged.


class Days:
    """What everybody did, day by day. Hours are those of the game."""

    def __init__(self):
        self.last, self.day, self.awake, self.work, self.wants, self.wrong = None, None, Counter(), Counter(), defaultdict(Counter), []

    def look(self, hour, people):
        """people: (name, trade, what they do, what they are missing). The answer is what was wrong with the day that has just ended."""
        past = 0 if self.last is None else hour - self.last
        self.last, day, ended = hour, int(hour // 24), []
        if self.day not in (None, day):
            ended = self.judge()
            self.awake, self.work, self.wants = Counter(), Counter(), defaultdict(Counter)
        self.day = day
        for name, trade, does, lacks in people:
            if not trade or ASLEEP.match(does or "") or INSIDE.match(does or ""):  # Children have no trade.
                continue
            self.awake[name] += past
            if not IDLE.match(does or ""):
                self.work[name] += past
            elif lacks:
                self.wants[name][re.sub(r"-?\d+(, -?\d+)*", "#", lacks)] += past
        return ended

    def judge(self):
        found = []
        for name, hours in sorted(self.awake.items()):
            what, longest = max(self.wants[name].items(), key=lambda w: w[1], default=("", 0))
            if hours >= AWAKE and self.work[name] < hours / 20:
                found.append(f"day {self.day}: {name} was awake for {hours:.0f} hours and did nothing. {what}")
            elif longest >= WANTS:
                found.append(f"day {self.day}: {name} was without this for {longest:.0f} hours: {what}")
        self.wrong += found
        return found


def main(engine, folder, minutes=25, speed=4):
    from camps import MIDDLE, Wild, camps, near, visit
    from grow import keep
    from server import FOUNDER, ROOT
    folder = Path(folder).resolve()
    assert (folder / "Saves").is_dir() and (folder / "ModData").is_dir(), f"No world in {folder}"
    s, count = Wild(engine, ROOT / "run/year", 48280), folder / "year.json"
    so_far = json.loads(count.read_text("utf-8")) if count.exists() else dict(Hours=0, People=[])
    for part in ("Saves", "ModData"):
        shutil.copytree(folder / part, s.data / part, dirs_exist_ok=True)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
    days, told, news = Days(), None, 0
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        at = max(camps(s), key=lambda c: "people" in c[1])[0]
        visit(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        year = s.host("year")
        chests = lambda: s.host(f"chests {x - 80},{y - 30},{z - 80} {x + 80},{y + 30},{z + 80}")  # noqa: E731
        first = began = s.host("hour")
        s.host(f"fast {speed}")
        end = time.time() + 60 * float(minutes)
        while time.time() < end:
            hour, people = s.host("hour"), [p for p in near(s, at, 160) if p["Village"]]
            assert people, "Nobody is left."
            for line in days.look(hour, [(p["Name"], p["Now"]["trade"], p["Now"]["activity"], p["Now"]["lacking"]) for p in people]):
                print(f"  {line}\n      In the chests: {chests()}", flush=True)
            names = sorted(p["Name"] for p in people)
            if names != told:
                told = names
                print(f"  hour {hour - first:6.1f}  {len(names)} people: {', '.join(names)}", flush=True)
            lines = [l.split("] ", 1)[-1].strip() for l in s.text().splitlines() if "Village: " in l]
            for l in lines[news:]:
                print(f"  hour {hour - first:6.1f}  * {l[:200]}", flush=True)
            news = len(lines)
            if hour - began > 24:
                began = hour
                s.healthy()
            time.sleep(1.5)
        went = s.host("fast 1")["Went"]
        s.host("pace start")
        time.sleep(20)
        pace, hours = s.host("pace stop"), s.host("hour") - first
        s.healthy()
    finally:
        s.stop()
    keep(s.data, folder)
    so_far = dict(Hours=so_far["Hours"] + hours, People=so_far["People"] + [len(told)])
    count.write_text(json.dumps(so_far), "utf-8")
    print(f"  The clock ran {went} times as fast. Steps of the server at the usual speed: {pace}", flush=True)
    assert not days.wrong, f"{len(days.wrong)} times somebody stood still for a day:\n" + "\n".join(days.wrong)
    print(f"PASS {hours / 24:.1f} days. In all {so_far['Hours'] / 24:.0f} of the {year / 24:.0f} days of a year, with {so_far['People'][0]} to {so_far['People'][-1]} people", flush=True)
    if so_far["Hours"] >= year:
        print("PASS a whole year", flush=True)


def check():
    def lived(does, lacks="", hours=24, asleep=8):
        days = Days()
        for n in range(4 * hours + 1):
            hour = 24 + n / 4
            days.look(hour, [("Ivo", "Smith", "Sleeping" if hour % 24 < asleep else does(hour % 24), lacks), ("Kid", "", "Strolling", "")])
        return days.wrong
    assert not lived(lambda h: "Forging"), "who works is fine"
    assert not lived(lambda h: "Forging" if h < 12 else "Strolling", "I still need 20 copper nuggets for my trade")[1:], "half a day is fine for the work"
    assert "did nothing" in lived(lambda h: "Strolling")[0], "a day without any work is found"
    assert "I still need # copper nuggets" in lived(lambda h: "Forging" if h < 10 else "Strolling", "I still need 20 copper nuggets for my trade")[0], "so is a wish that nobody fulfils"
    assert not lived(lambda h: "Seeking shelter"), "a storm is no fault"
    assert not lived(lambda h: "Strolling", hours=23), "a day counts when it has ended"
    print("PASS days without work are found, and only those")


if __name__ == "__main__":
    if sys.argv[1:] == ["check"]:
        check()
    elif len(sys.argv) in (3, 4, 5):
        main(Path(sys.argv[1]).resolve(), *sys.argv[2:])
    else:
        raise SystemExit(__doc__)

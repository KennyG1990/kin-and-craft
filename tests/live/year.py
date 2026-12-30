"""#529: the winter of a community that nobody helps, a piece at a time.

    python -B tests/live/year.py <engine folder> <folder of the world> [<minutes> [<how many times as fast>]]
    python -B tests/live/year.py pace <engine folder> <folder of the world> [<how many times as fast>]
    python -B tests/live/year.py check

It goes on from the world in that folder for so many minutes, 25 without a number, with a clock that runs four times as fast. Then
it puts the world back there, and the next call goes on where this one has ended. The first piece gives the world short months, as
many days each as it takes to begin in October. The last one ends in the middle of March and says so.

Nobody gives them anything, and the weather, the monsters and the newcomers are those of every world. A piece passes when the server
had no error, nobody died, and nobody did nothing, was hungry or wanted the same thing for a whole day. For each of these it says what
they were missing and what lay in the chests, so that everybody can see whether it was there.

"pace" shows whether the fast clock is fair. The same people live the same ten hours of a day twice, once at the usual speed, and
they have to work as much and to change from one work to the next as often. It takes half an hour and leaves the world as it was.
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
        self.last, self.day, self.awake, self.work, self.hungry, self.wants, self.wrong = None, None, Counter(), Counter(), Counter(), defaultdict(Counter), []

    def look(self, hour, people):
        """people: (name, trade, what they do, what they are missing, whether they are hungry). The answer is what was wrong with the day that has just ended."""
        past = 0 if self.last is None else hour - self.last
        self.last, day, ended = hour, int(hour // 24), []
        if self.day not in (None, day):
            ended = self.judge()
            self.awake, self.work, self.hungry, self.wants = Counter(), Counter(), Counter(), defaultdict(Counter)
        self.day = day
        for name, trade, does, lacks, hungry in people:
            self.hungry[name] += past if hungry else 0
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
        found += [f"day {self.day}: {name} was hungry for {hours:.0f} hours" for name, hours in sorted(self.hungry.items()) if hours >= 20]
        self.wrong += found
        return found


class Winter:
    """A server with the world of that folder, and whoever lives in the largest village there."""

    def __init__(self, engine, folder, days=None):
        from camps import MIDDLE, Wild, camps, visit
        from server import FOUNDER, ROOT
        self.folder, self.s = Path(folder).resolve(), Wild(engine, ROOT / "run/year", 48280)
        assert (self.folder / "Saves").is_dir() and (self.folder / "ModData").is_dir(), f"No world in {self.folder}"
        s = self.s
        for part in ("Saves", "ModData"):
            shutil.copytree(self.folder / part, s.data / part, dirs_exist_ok=True)
        (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
        (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        if days:
            if days == "october":
                hours = s.host("hour")
                days = min(range(3, 9), key=lambda n: abs(hours / 24 / n % 12 - 9.3))  # So many days for a month, and it is October now.
            s.do(f"worldconfig daysPerMonth {days}")
            s.stop()
            s.start()  # The game only reads it when a world opens.
            s.join(FOUNDER, (MIDDLE, 150, MIDDLE))
        s.host(f"mode {FOUNDER} Spectator")
        self.at = max(camps(s), key=lambda c: "people" in c[1])[0]
        visit(s, self.at)
        self.x, self.y, self.z = MIDDLE + self.at[0], self.at[1], MIDDLE + self.at[2]

    def people(self):
        from camps import near
        return [p for p in near(self.s, self.at, 160) if p["Village"]]

    def chests(self):
        x, y, z = self.x, self.y, self.z
        return self.s.host(f"chests {x - 80},{y - 30},{z - 80} {x + 80},{y + 30},{z + 80}")


def seen(people):
    return [(p["Name"], p["Now"]["trade"], p["Now"]["activity"], p["Now"]["lacking"], p["Now"]["hungry"]) for p in people]


def main(engine, folder, minutes=25, speed=4):
    from grow import keep
    count = Path(folder).resolve() / "year.json"
    so_far = json.loads(count.read_text("utf-8")) if count.exists() else None
    w = Winter(engine, folder, None if so_far else "october")
    s, days, told, news, so_far = w.s, Days(), {}, 0, so_far or dict(Hours=0, People=[])
    try:
        first = began = s.host("hour")
        print(f"  The month is {s.host('month')['Month']:.1f}, counted from 0 for January", flush=True)
        s.host(f"fast {speed}")
        end = time.time() + 60 * float(minutes)
        while time.time() < end and not (s.host("month")["Month"] < 6 and s.host("month")["Month"] >= 2.5):
            hour, people = s.host("hour"), w.people()
            for line in days.look(hour, seen(people)):
                print(f"  {line}\n      In the chests: {w.chests()}", flush=True)
            names = {p["Id"]: p["Name"] for p in people}
            gone = {i: n for i, n in told.items() if i not in {p["Id"] for p in s.host("people")}}
            assert not gone, f"Gone in hour {hour - first:.1f}: {sorted(gone.values())}"
            if names.keys() != told.keys():
                told |= names
                print(f"  hour {hour - first:6.1f}  {len(names)} people: {', '.join(sorted(names.values()))}", flush=True)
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
        pace, hours, month = s.host("pace stop"), s.host("hour") - first, s.host("month")["Month"]
        s.healthy()
    finally:
        s.stop()
    keep(s.data, w.folder)
    count.write_text(json.dumps(so_far := dict(Hours=so_far["Hours"] + hours, People=so_far["People"] + [len(told)])), "utf-8")
    print(f"  The clock ran {went} times as fast. Steps of the server at the usual speed: {pace}", flush=True)
    assert not days.wrong, f"{len(days.wrong)} times somebody was without something for a day:\n" + "\n".join(days.wrong)
    print(f"PASS {hours / 24:.1f} days, {so_far['Hours'] / 24:.0f} in all, with {so_far['People'][0]} to {so_far['People'][-1]} people. The month is {month:.1f}", flush=True)
    if 2.5 <= month < 6:
        print("PASS the winter is over, and everybody is still there", flush=True)


def pace(engine, folder, speed=4):
    found = {}
    for times in (1, float(speed)):
        w = Winter(engine, folder)
        s, days, does, changes = w.s, Days(), {}, 0
        try:
            s.do("time set 8", "time set")
            wood = lambda: sum(n for k, n in w.chests().items() if k.startswith(("log-", "firewood", "stick", "plank-")))  # noqa: E731
            parts = lambda: sum(b["Left"] for b in s.host("works"))  # noqa: E731
            before, missing, first = wood(), parts(), s.host("hour")
            s.host(f"fast {times}")
            while (hour := s.host("hour")) < first + 10:
                people = seen(w.people())
                days.look(hour, people)
                for name, trade, now, *_ in people:
                    if trade and now != does.get(name) and not IDLE.match(now or ""):
                        changes += 1
                    does[name] = now
                time.sleep(6 / times)  # As often for them at both speeds.
            went = s.host("fast 1")["Went"]
            awake = sum(days.awake.values())
            found[times] = dict(Went=went, Work=sum(days.work.values()) / awake, Changes=changes / awake, Wood=wood() - before, Parts=missing - parts())
            print(f"  {times:g} times as fast: {found[times]}", flush=True)
            s.healthy()
        finally:
            s.stop()
    slow, fast = found.values()
    assert fast["Went"] > .75 * float(speed), "The computer cannot keep up."
    for what in ("Work", "Changes"):
        assert .75 < fast[what] / slow[what] < 1.33, f"They do not do the same: {what} {slow[what]:.2f} and {fast[what]:.2f}"
    print("PASS they work as much and change as often as at the usual speed", flush=True)


def check():
    def lived(does, lacks="", hours=24, asleep=8, hungry=""):
        days = Days()
        for n in range(4 * hours + 1):
            hour = 24 + n / 4
            days.look(hour, [("Ivo", "Smith", "Sleeping" if hour % 24 < asleep else does(hour % 24), lacks, hungry), ("Kid", "", "Strolling", "", "")])
        return days.wrong
    assert not lived(lambda h: "Forging"), "who works is fine"
    assert not lived(lambda h: "Forging" if h < 12 else "Strolling", "I still need 20 copper nuggets for my trade")[1:], "half a day is fine for the work"
    assert "did nothing" in lived(lambda h: "Strolling")[0], "a day without any work is found"
    assert "I still need # copper nuggets" in lived(lambda h: "Forging" if h < 10 else "Strolling", "I still need 20 copper nuggets for my trade")[0], "so is a wish that nobody fulfils"
    assert not lived(lambda h: "Seeking shelter"), "a storm is no fault"
    assert "was hungry" in lived(lambda h: "Forging", hungry="nothing")[0], "so is a day without food"
    assert not lived(lambda h: "Strolling", hours=23), "a day counts when it has ended"
    print("PASS days without work are found, and only those")


if __name__ == "__main__":
    if sys.argv[1:] == ["check"]:
        check()
    elif sys.argv[1:2] == ["pace"] and len(sys.argv) in (4, 5):
        pace(Path(sys.argv[2]).resolve(), *sys.argv[3:])
    elif len(sys.argv) in (3, 4, 5):
        main(Path(sys.argv[1]).resolve(), *sys.argv[2:])
    else:
        raise SystemExit(__doc__)

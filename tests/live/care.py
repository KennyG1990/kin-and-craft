"""Live trial: a baby is looked after (#460), and somebody takes it in when both parents are dead (#462).

    python -B tests/live/care.py <folder with SocietySim.Cli.dll> <saved world> [small]

In the saved world a couple of a camp has a baby. On one day somebody has to come to it at least four times and stay for a while, first of
all its mother, and she has to have more than half of the day for something else. The server ends while she is with it. Then she dies, and
on the same day its father has to come in her place. He dies too, and somebody has to take the child in and come to it. Both have to be
known after a restart. With "small" the child can walk already, so whoever comes to it has to find it, and it has to wait for them.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/care", 47960
STAYS = 30  # Seconds. A visit takes forty, and this looks once a second or less often.


def main(engine, saved, small=""):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "DaysToGrowUp": %d}' % (12 if small else 27), "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        def begin():
            s.start()
            s.host("peace")
            s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
            s.host(f"mode {FOUNDER} Spectator")
            s.do("time calendarspeedmul 1", "1")  # An hour is a minute.
            at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
            visit(s, at)
            settled(s, at)
            return at
        at = begin()
        s.do("time set 7", "time set")
        baby = wait(lambda: next((p for p in near(s, at) if p["Kind"].startswith(("baby-", "child-"))), None), 90, "the baby in this world", 2)
        if small and baby["Kind"].startswith("baby-"):
            s.do("time add 3 days", "")
            s.do("time set 7", "time set")
            baby = wait(lambda: next((p for p in near(s, at) if p["Name"] == baby["Name"] and p["Kind"].startswith("child-small-")), None), 120, "the child to walk", 2)
        name = baby["Name"]
        story = baby["Now"]["story"]
        parents = re.search(r"My parents are (\w+) and (\w+)", story).groups()
        print(f"{name}: {story}", flush=True)
        last, visits, whole, does, restart, since, instead, slept = {}, [], [], {p: Counter() for p in parents}, True, {}, [], {}

        def look():
            nonlocal restart
            hour = float(s.host("hour")) % 24
            here = near(s, at)
            for p in here:
                who, now = p["Name"], p["Now"]["activity"] or ""
                if now.startswith("Sleeping"):
                    slept[who] = hour
                if who == parents[1] and now.endswith(" " + name) and not (last.get(who) or "").endswith(" " + name):
                    # He may have set out before she was up.
                    late = hour - slept.get(parents[0], -9) < 1
                    instead.append((round(hour, 1), "sleep" if late else next((q["Now"]["activity"] for q in here if q["Name"] == parents[0]), "gone")))
                    print(f"  {hour:4.1f} h  {who} goes, because {parents[0]} is at this: {instead[-1][1]}", flush=True)
                if who in parents:
                    does[who][re.sub(r"\d+", "#", now)] += 1
                if last.get(who) == now:
                    continue
                if last.get(who) == "Sitting with " + name and who in since and time.monotonic() - since.pop(who) >= STAYS:
                    whole.append((who, round(hour, 1)))
                last[who] = now
                if now == "Sitting with " + name:
                    visits.append((who, round(hour, 1)))
                    since[who] = time.monotonic()
                    print(f"  {hour:4.1f} h  {who} is with {name}", flush=True)
                    if restart and len(visits) == 2:
                        restart = False
                        s.stop()
                        begin()
                        last.clear()
                        since.clear()
                        visits.pop()  # It was not over, so it counts when they come again.
                        print("  The server ended in the middle of this visit.", flush=True)
            s.healthy("was born in")  # The nights go by at once, so another mother may not get home in time.
            return hour
        wait(lambda: look() >= 21.5, 1500, "the evening", 1)
        for who in parents:
            print(f"  {who}: {does[who].most_common(9)}", flush=True)
        mother = parents[0]  # It says "My parents are", and then her first.
        assert len(whole) >= (2 if small else 4) and not restart, (whole, visits)
        assert len(visits) <= len(whole) + 2, ("They do not stay.", whole, visits)
        turns = Counter(w for w, _ in whole)
        assert turns[mother] == max(turns.values()), ("Her turn comes first.", whole)
        # He goes when she sleeps or works, and not when she has time.
        # Just after the clock was set to seven nobody has seen it for days. Then whoever is free in that second goes.
        assert not any(re.match("Strolling|Resting|Visiting", doing or "") for when, doing in instead if when > 8.5), ("She had time.", instead)
        busy = {w: 100 * sum(n for a, n in does[w].items() if a.endswith(" " + name)) // sum(does[w].values()) for w in parents}
        waits = {w: 100 * does[w]["Waiting for the workshop door"] // sum(does[w].values()) for w in parents}
        assert busy[mother] < 50 and max(waits.values()) < 10, ("They have no time for anything else.", busy, waits)
        print(f"PASS {len(whole)} whole visits of {len(visits)} on one day: {whole}. With {name} and on the way there: {busy} %, waiting at a door: {waits} %", flush=True)
        s.do("time set 8", "time set")
        ids = {p["Name"]: p["Id"] for p in near(s, at)}
        s.host(f"hurt {ids[mother]} 1000")
        other = next(p for p in parents if p != mother)
        visits.clear()
        whole.clear()
        died = float(s.host("hour"))
        wait(lambda: look() and whole, 660, f"{other} to come and stay", 1)
        assert whole[0][0] == other and float(s.host("hour")) - died < 10, (whole, visits)
        print(f"PASS {mother} is dead, and {other} comes on the same day, at {whole[0][1]} h", flush=True)
        # #462. Nobody is left but the others of the camp.
        s.host(f"hurt {ids[other]} 1000")
        visits.clear()
        began = float(s.host("hour"))
        parents = [p for p in ids if p not in parents and p != name]
        does.update({p: Counter() for p in parents})
        taken = wait(lambda: look() and re.search(r"Village: (\w+) in .* takes in " + name + r", whose parents are gone: ([^.\n]*)\.", s.text()), 1500, "somebody to take the child in", 1)
        hours = float(s.host("hour")) - began
        assert hours < 24, f"It took {hours:.0f} hours."
        assert mother in taken[2] and other in taken[2], ("Nobody knows who the parents were.", taken[0])
        print(f"PASS {taken[1]} takes {name} in {hours:.1f} hours after the death of {other}. The parents were {taken[2]}.", flush=True)
        visits.clear()
        whole.clear()
        wait(lambda: look() and whole, 900, f"{taken[1]} to come and stay", 1)
        assert whole[0][0] == taken[1], (whole, visits)
        print(f"PASS {taken[1]} is with {name} at {whole[0][1]} h", flush=True)
        s.stop()
        begin()
        now = {p["Name"]: p["Now"] for p in near(s, at)}
        assert mother in now[name]["story"] and other in now[name]["story"] and f"{taken[1]} took me in" in now[name]["story"], now[name]["story"]
        wait(lambda: any(f"took in {name}" in (p["Now"]["family"] or "") for p in near(s, at) if p["Name"] == taken[1]), 120, "the new parent to speak of it", 2)
        print(f"PASS after a restart both know it: {now[name]['story']}", flush=True)
        s.healthy("was born in")
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

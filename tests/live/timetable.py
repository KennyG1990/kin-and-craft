"""Live trial: five people with five different days keep to them (#546).

    python -B tests/live/timetable.py <folder with SocietySim.Cli.dll> <saved world> [days]

With less than one day it only looks at what the window can do and what a restart keeps.

The saved world has a camp whose people have houses and beds. A player who has no say there sends a day for somebody, and nothing changes.
Then they help to manage the village, and each person gets a day of their own through the same message that the window sends. The trial looks
at everybody every two seconds and writes down in which hour they work, sleep or are free. The server is restarted once in between.
"""
import collections
import json
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/timetable", 48246
PACKET, PAGE = 52494, 52516
DAYS = {"day": "sssssswwwwwwlwwwwwllllss", "early": "sssswwwwwwwlwwwwllllssss", "late": "lsssssssswwwwwlwwwwwllll", "parent": "ssssssaaawwwllwwwlllllss",
        "night": "wwwwwwlssssssssaaallwwww"}
KINDS = {"s": "sleep", "w": "work", "l": "free", "a": "anything"}
LATE = .75  # Hours. What is nearly done may take half an hour more, and the look every two seconds is not exact.


def page(s, what, value=None):
    """What a button of the window sends. The answer is what the window gets."""
    heard = lambda: [json.loads(h["Data"]) for h in s.host("heard " + FOUNDER) if h.get("Click") == PAGE]  # noqa: E731
    s.host(f"click {FOUNDER} me {PAGE} " + json.dumps(dict(Of=page.of, What=what, Value=value, Count=0)))
    answer = wait(lambda: next((a for a in heard() if a["Asked"] == what), None), 15, "an answer", .2)
    page.of = answer["Id"]
    time.sleep(.6)  # Nobody presses faster than that.
    return answer


page.of = None


def main(engine, saved, days=2):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()

        def ready():
            s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
            s.host("peace")
            s.host("rain 0")
            s.do("time calendarspeedmul 0.5", "0.5")
            s.host(f"mode {FOUNDER} Spectator")
        ready()
        at, name = next(c for c in camps(s) if "nobody" not in c[1])
        visit(s, at)
        people = settled(s, at)
        print(f"{name}: " + ", ".join(f"{p['Name']} ({p['Now']['trade']})" for p in people), flush=True)
        first = people[0]
        send = lambda p, day: s.host(f"click {FOUNDER} {p['Id']} {PACKET} {day}")  # noqa: E731
        has = lambda p: s.host(f"timetable {p['Id']}")  # noqa: E731
        send(first, DAYS["day"])
        time.sleep(1)
        assert has(first) == "", "A stranger has set the day of somebody."
        print("PASS a player who has no say there changes nothing", flush=True)
        s.host(f"manages {FOUNDER} {first['Id']}")
        for bad in ("w" * 24, "ssss", DAYS["day"].replace("l", "x"), "long"):
            send(first, bad)
        time.sleep(1)
        assert has(first) == "", "What is no day has been taken."
        print("PASS what is no day changes nothing", flush=True)
        # Days of one's own (#546).
        assert page(s, None)["Days"] == {"Own": None, "New": None}
        assert page(s, "keepday", DAYS["late"] + "Market day")["Problem"] is None
        assert page(s, "keepday", DAYS["early"] + "Harvest")["Problem"] is None
        for bad in (DAYS["day"], DAYS["day"] + "<b>", "ssss", "w" * 24 + "No sleep"):
            assert page(s, "keepday", bad)["Problem"], bad
        assert page(s, "dropday", "harvest")["Problem"] is None and page(s, "dropday", "Harvest")["Problem"]
        kept = page(s, "newday", DAYS["parent"])["Days"]
        assert kept == {"Own": [{"Name": "Market day", "Day": DAYS["late"]}], "New": DAYS["parent"]}, kept
        assert not any(has(p) for p in people), "Somebody who lives there already has got the day for newcomers."
        print("PASS a day is saved under a name and forgotten again, and the day for newcomers changes nobody who lives there", flush=True)
        given = {}
        order = sorted(people, key=lambda p: p["Now"]["trade"] != "Guard")  # A guard has the night.
        for p, kind in zip(order, ["night", "day", "early", "late", "parent"]):
            send(p, DAYS[kind])
            wait(lambda: has(p) == DAYS[kind], 10, f"{p['Name']} to have a day", .5)
            given[p["Id"]] = kind
        print("PASS " + ", ".join(f"{p['Name']}: {given[p['Id']]}" for p in order if p["Id"] in given), flush=True)

        spent = collections.defaultdict(collections.Counter)  # Person and kind of hour: how often each thing was seen.
        begun, last, over, why = collections.defaultdict(list), {}, {}, collections.defaultdict(collections.Counter)
        start = s.host("hour")
        again = False
        while (hour := s.host("hour")) - start < 24 * float(days):
            s.healthy()
            s.host(f"calm {MIDDLE + at[0]},{MIDDLE + at[2]} 100")
            for p in near(s, at, 150):
                if p["Id"] not in given:
                    continue
                day, now = DAYS[given[p["Id"]]], p["Now"]
                kind, doing = KINDS[day[int(hour % 24)]], now["activity"] or ""
                works = (now["job"] or "") not in ("", "done")
                what = "asleep" if doing == "Sleeping" else "at work" if works else "eating" if "eat" in doing.lower() or "Sitting with" in doing else "else"
                if hour - start > 1:
                    spent[p["Name"], kind][what] += 1
                if kind == "free" and what == "at work" or kind == "sleep" and what != "asleep":
                    why[p["Name"], kind][doing] += 1
                if works and not last.get(p["Id"]):
                    begun[p["Name"], kind].append((round(hour % 24, 1), doing, now["hungry"]))
                    if kind in ("free", "sleep"):
                        print(f"  {hour % 24:4.1f} h  {p['Name']} begins in an hour for {kind}: {doing} (hungry: {now['hungry']})", flush=True)
                if works and kind == "free":
                    n, h = 0, hour % 24
                    while KINDS[day[int(h - n) % 24]] == "free":
                        n += 1
                    late = h - int(h) + n - 1
                    if late > over.get(p["Name"], (0,))[0]:
                        over[p["Name"]] = late, doing
                last[p["Id"]] = works
            if not again and hour - start > 12 * float(days):
                again = True
                s.stop()
                s.start()
                ready()
                visit(s, at)
                people = settled(s, at)
                assert {p["Id"]: has(p) for p in people if p["Id"] in given} == {i: DAYS[k] for i, k in given.items()}, "Somebody has lost their day."
                assert page(s, None)["Days"] == kept, "The saved days are gone."
                print("PASS after a restart everybody has their day, and the saved ones are there", flush=True)
                last.clear()
                if float(days) < 1:
                    return
            time.sleep(2)
        for (who, kind), did in sorted(spent.items()):
            print(f"  {who:8} {kind:9} " + ", ".join(f"{w} {100 * n // sum(did.values())}%" for w, n in did.most_common()) + f"   began {len(begun[who, kind])}", flush=True)
        for (who, kind), did in sorted(why.items()):
            print(f"  {who} in hours for {kind}: " + ", ".join(f"{w} {n}" for w, n in did.most_common(5)), flush=True)
        print("  longest work after the end of work:", {w: (round(o[0], 2), o[1]) for w, o in over.items()}, flush=True)
        (HOME / "report.json").write_text(json.dumps(dict(spent=[(k, v) for k, v in spent.items()], begun=[(k, v) for k, v in begun.items()], over=over)), "utf-8")
        wrong = [(k, b) for k, all_ in begun.items() if k[1] in ("free", "sleep") for b in all_ if b[2] != "nothing"]
        assert not wrong, ("Somebody began work in their free hours.", wrong)
        assert all(o[0] <= LATE for o in over.values()), ("Somebody worked too long.", over)
        for who in {k[0] for k in spent}:
            night = spent[who, "sleep"]
            assert night["asleep"] > .85 * sum(night.values()), (who, night)
        assert sum(spent[k]["at work"] for k in spent if k[1] == "work") > 0, "Nobody worked."
        print("PASS everybody kept to their day", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

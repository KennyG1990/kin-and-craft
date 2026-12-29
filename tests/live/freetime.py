"""Live trial: what the people of a camp do in their free hours (#545).

    python -B tests/live/freetime.py <folder with SocietySim.Cli.dll> <saved world> [evenings]

The saved world has a camp with a fire, whose people have houses and beds. Each evening from five to nine is free for all of them. The trial looks at everybody every second and writes down
what they do. Nobody may stand about for long, each of them has to do at least three different things, and they must not all do the same.
"""
import collections
import json
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/freetime", 48242
DAY = "sssssswwwwwwwwwwwllllass"
FUN = {"fire": "Sitting by the fire", "talk": "Talking with", "walk": "Enjoying the walk", "stroll": "Going for a walk with", "dance": "Dancing by", "stones": "Skipping stones", "child": "Playing with",
       "animal": "Spending time with", "view": "Looking out over", "prayer": "Having a quiet moment", "rest": "Taking a rest"}
WAY = ("Going to", "Going for a walk", "Waiting for")
MEAL = ("Getting something", "Eating", "Sitting with the others", "Putting my bowl")


def main(engine, saved, evenings=3):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host("peace")
        s.host("rain 0")
        s.do("time calendarspeedmul 0.5", "0.5")
        s.host(f"mode {FOUNDER} Spectator")
        at, name = next(c for c in camps(s) if "nobody" not in c[1])
        visit(s, at, aside=40)  # Not so close that they greet somebody all the time.
        people = settled(s, at)
        for p in people:
            s.host(f"timetable {p['Id']} {DAY}")
        print(f"{name}: " + ", ".join(f"{p['Name']} ({p['Now']['trade']})" for p in people), flush=True)
        did, stood, longest, seen = collections.defaultdict(list), {}, {}, collections.Counter()
        for evening in range(int(evenings)):
            s.do("time set 16.7", "time set")
            print(f"Evening {evening + 1}", flush=True)
            last = {}
            began = time.monotonic()
            while (hour := s.host("hour") % 24) < 21:
                s.healthy()
                s.host(f"calm {MIDDLE + at[0]},{MIDDLE + at[2]} 100")
                for p in near(s, at, 150):
                    doing = p["Now"]["activity"] or ""
                    does = next((c for c in ("stroll", *FUN) if doing.startswith(FUN[c])), None)
                    what = does or ("way" if doing.startswith(WAY) else "meal" if doing.startswith(MEAL) else "work" if (p["Now"]["job"] or "") not in ("", "done") else "nothing")
                    if hour > 17.1:
                        seen[what] += 1
                    if does not in (None, "rest") and last.get(p["Id"]) != doing:
                        did[p["Name"]].append((evening, does))
                        print(f"  {hour:5.2f} h  {p['Name']}: {doing}", flush=True)
                    last[p["Id"]] = doing
                    now = time.monotonic()
                    if what == "nothing" and hour > 17.3:
                        since = stood.setdefault(p["Id"], (now, doing))
                        if now - since[0] > longest.get(p["Name"], (0,))[0]:
                            longest[p["Name"]] = round(now - since[0]), doing
                    else:
                        stood.pop(p["Id"], None)
                time.sleep(1)
                assert time.monotonic() - began < 1200, "The evening does not end."
        for who, things in sorted(did.items()):
            print(f"  {who}: " + ", ".join(f"{c} {n}" for c, n in collections.Counter(c for _, c in things).most_common()), flush=True)
        total = sum(seen.values())
        print("  of all looks: " + ", ".join(f"{c} {100 * n // total}%" for c, n in seen.most_common()), flush=True)
        print("  longest without anything to do, in seconds:", longest, flush=True)
        (HOME / "report.json").write_text(json.dumps(dict(did=did, seen=seen, longest=longest)), "utf-8")
        assert "would like to do" not in s.text() and "enjoy their free time" not in s.text(), re.findall(".*free time.*", s.text())[:3]
        few = {p["Name"]: len({c for _, c in did[p["Name"]]}) for p in people}
        assert min(few.values()) >= 3, ("Somebody did too little.", few)
        assert len({c for d in did.values() for _, c in d}) >= 5, "Hardly anything happens here."
        assert sum(seen[c] for c in FUN if c != "rest") > .5 * total, "Most of the evening they do nothing."
        assert max((n for n, _ in longest.values()), default=0) <= 15, longest
        print("PASS the people of the camp spend their evenings in their own ways", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

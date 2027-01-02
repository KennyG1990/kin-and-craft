"""Live trial: the first cottage gets its door as soon as there are logs and a saw, and the next house begins (#941).

    python -B tests/live/firstdoor.py <engine folder> <folder with the kept world of firstday.py>

It begins where firstday.py has ended: the cottage lacks nothing but its door, a saw lies in a chest, and the wood cutter has brought logs home. Nobody gives an order. It takes about five
minutes, and fails when nothing has moved on for an hour and a half of a day.
"""
import json
from pathlib import Path
import shutil
import sys

from firstday import QUIET, Calm
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/firstdoor", 48304
STILL = 1.5


def main(engine, folder):
    x, y, z = json.loads((Path(folder) / "village.json").read_text("utf-8"))["Middle"]
    s = Calm(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(Path(folder) / part, s.data / part, dirs_exist_ok=True)
    clock = lambda: s.host("hour")  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (x + 10, y + 1, z + 10), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.25", "")
        s.host("rain 0")
        area = f"{x - 48},{y - 12},{z - 48} {x + 48},{y + 16},{z + 48}"
        thea = wait(lambda: next((p["Id"] for p in s.host("people") if p["Name"] == "Thea"), None), 60, "the builder", 1)
        chests = {c: s.host(f"chest {c}") for kind in ("chest-", "stationarybasket") for c in s.host(f"find {area} {kind}")}
        for c, goods in chests.items():
            print(f"  In {c}: {goods}", flush=True)
        assert any("saw-copper" in goods for goods in chests.values()), "FAIL There is no saw, so this shows nothing"
        assert any(k.startswith("log-placed-") for goods in chests.values() for k in goods), "FAIL There are no logs, so this shows nothing"
        assert not s.host(f"find {area} door-"), "FAIL There is a door already, so this shows nothing"
        began, told = clock(), {}

        def look():
            s.healthy()
            for p in s.host("people"):
                now = p["Now"]["activity"] or "", p["Now"]["lacking"] or ""
                if now != told.get(p["Id"]) and not now[0].startswith(QUIET):
                    print(f"  {clock() - began:5.1f} h  {p['Name']}: {now[0]}" + (f" ({now[1]})" if now[1] and now[1] != now[0] else "") + f" {p['Pack'] or ''}", flush=True)
                told[p["Id"]] = now
            return s.host(f"estate {FOUNDER} {thea} {{}}")["Reply"]["Places"]

        def until(done, words):
            now, still, before = clock(), 0.0, None
            while not done(places := look()):
                then, now = now, clock()
                state = [(b["Plan"], b["Left"]) for b in s.host("works")], [(p["Plan"], p["State"]) for p in places], [p["Pack"] for p in s.host("people")]
                still = 0.0 if state != before else still + now - then
                before = state
                assert still < STILL and now - began < 8, f"FAIL Nothing has moved on for {still:.1f} hours, and there is no {words}: {told}, {state}, {s.host(f'chests {area}')}"
                wait(lambda: clock() > now + .01, 60, "the clock", 1)
            print(f"PASS after {clock() - began:.1f} hours", words, flush=True)
        until(lambda now: any(p["Plan"] == "home" and p["State"] == "stands" for p in now), "a finished cottage")
        doors = s.host(f"find {area} door-")
        assert doors, "FAIL The cottage stands without a door"
        print(f"PASS it has a door at {doors[0]}", flush=True)
        until(lambda now: sum(p["Plan"] == "home" for p in now) > 1, "a plan for the next house, which nobody has asked for")
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

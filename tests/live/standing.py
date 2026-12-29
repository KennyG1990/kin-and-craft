"""Live trial: what somebody is to the others in their village (#549).

    python -B tests/live/standing.py <folder with SocietySim.Cli.dll> <saved world>

The saved world has a camp whose people have lived there for some days. All of them have a standing at once, from their oldest agreement. Then two get the same twenty days and the same work,
and one of these two kills a wolf that has just bitten somebody else. They are ahead from then on, and a newcomer asks them. The server is restarted once.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/standing", 48060
STEPS = ["new", "settled", "trusted", "respected", "elder"]


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host("peace")
        s.do("time set 10", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.host(f"mode {FOUNDER} Spectator")
        at, name = next(c for c in camps(s) if "nobody" not in c[1])
        visit(s, at)
        people = settled(s, at)
        s.host(f"manages {FOUNDER} {people[0]['Id']}")  # Only players with a rank there hear what is new.
        merit = lambda p: s.host(f"merit {p['Id']}")  # noqa: E731

        def look(hours=1):
            s.do(f"time add {hours} hours", "")
            time.sleep(3)
            s.healthy()
            return {p["Name"]: merit(p) for p in people}

        wait(lambda: all(m["Standing"] in STEPS for m in map(merit, people)), 30, "everybody to have a standing", 2)
        for p in people:
            print(f"  {p['Name']}: {merit(p)}", flush=True)
        assert max(merit(p)["Days"] for p in people) > 1, "Nobody has the days from before."
        print(f"PASS {len(people)} people of {name} have a standing from the days and the work before there was one", flush=True)

        old, brave, bitten, late = people[:4]
        for p, days, jobs in (old, 20, 50), (brave, 20, 50), (bitten, 5, 9), (late, 0, 0):
            s.host(f"lived {p['Id']} {days} {jobs}")
        for p in people[4:]:
            s.host(f"lived {p['Id']} 1 1")
        here = look()
        assert here[old["Name"]]["Standing"] == here[brave["Name"]]["Standing"] == "trusted" and here[late["Name"]]["Standing"] == "new", here
        wolf = s.host(f"spawn game:wolf-eurasian-adult-male {MIDDLE + at[0] + 30},{at[1]},{MIDDLE + at[2] + 30}")
        assert s.host(f"strike {brave['Id']} {wolf}") and merit(brave)["Saved"] == 0, merit(brave)
        wolf = s.host(f"spawn game:wolf-eurasian-adult-male {MIDDLE + at[0] + 30},{at[1]},{MIDDLE + at[2] + 30}")
        s.host(f"hurt {bitten['Id']} 1 {wolf}")
        assert s.host(f"strike {brave['Id']} {wolf}")
        here = look()
        did = here[brave["Name"]]
        assert did["Saved"] == 1 and did["Turn"] == 0 and here[old["Name"]]["Turn"] == 1, here
        assert here[late["Name"]]["Guide"] == brave["Name"] and here[brave["Name"]]["Guide"] == "", here
        print(f"PASS {brave['Name']} saved {bitten['Name']} and is ahead of {old['Name']}, who came on the same day. {late['Name']} is new and asks {brave['Name']}", flush=True)

        s.host(f"lived {old['Id']} 40 200")
        here = look()
        assert here[old["Name"]]["Standing"] == "respected" and here[old["Name"]]["Turn"] == 0 and here[late["Name"]]["Guide"] == old["Name"], here
        assert f"{old['Name']} is respected here now, after 40 days." in s.text() or any("is respected here now" in (h.get("Say") or "") for h in s.host("heard " + FOUNDER)), f"Nobody was told: {s.host('heard ' + FOUNDER)}"
        print(f"PASS {old['Name']} has done more for longer, is respected now, and everybody was told", flush=True)
        s.stop()
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        visit(s, at)
        people = settled(s, at)
        again = {p["Name"]: merit(p) for p in people}
        for who, m in again.items():
            assert all(m[k] == here[who][k] for k in ("Standing", "Jobs", "Homes", "Foes", "Saved", "Raised")) and abs(m["Days"] - here[who]["Days"]) < .5, (who, m, here[who])
        print("PASS a restart keeps all of it", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

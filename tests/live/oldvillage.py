"""Live trial: a village that was founded in an earlier version goes on in this one, and looks after itself from then on (#892).

    python -B tests/live/oldvillage.py <engine folder> make <folder>    # with the earlier version: this file and ownvillage.py in its tests/live
    python -B tests/live/oldvillage.py <engine folder> <folder>         # with this version

The earlier version founds a village, puts up the hut of the player, and hires two builders, a wood cutter and a cook. Two of them sleep in the hut. Then its world is kept. This version opens
it: everybody has the same bed, workplace and trade as before, the chest that the player keeps for themselves holds the same, and they begin to look after themselves.
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from newcomers import World
from ownvillage import PAGE, PEOPLE, begin
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/oldvillage", 48228
HIRED = (0, 1, 2, 5)


def known(s):
    """What must be the same afterwards."""
    return {p["Name"]: (p["Village"], p["Home"], p["Now"]["trade"], p["Now"]["duty"]) for p in s.host("people")}


def make(engine, folder):
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    try:
        s.start()
        middle, beds, private, _, hire = begin(s)
        for n in HIRED:
            hire(*PEOPLE[n], beds[n])
        time.sleep(20)
        places = s.do("villagepact workplace", "")
        kept = dict(Middle=middle, Private=private, People=known(s), Places=places, Chest=s.host("chest " + spot(private)))
    finally:
        s.stop()
    folder = Path(folder)
    folder.mkdir(parents=True)
    for part in ("Saves", "ModData"):
        shutil.copytree(s.data / part, folder / part)
    (folder / "before.json").write_text(json.dumps(kept), "utf-8")
    print(f"PASS the world of the earlier version is kept, with {len(kept['People'])} people", flush=True)


def go(engine, folder):
    before = json.loads((Path(folder) / "before.json").read_text("utf-8"))
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(Path(folder) / part, s.data / part, dirs_exist_ok=True)
    try:
        s.start()
        x, y, z = before["Middle"]
        s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")
        s.do("time calendarspeedmul 0.5", "0.5")
        now = wait(lambda: known(s) if len(s.host("people")) == len(before["People"]) else None, 90, "everybody", 1)
        assert {k: list(v) for k, v in now.items()} == before["People"], (before["People"], now)
        assert s.do("villagepact workplace", "") == before["Places"]
        print(f"PASS all {len(now)} people live and work where they did", flush=True)
        wait(lambda: "looks after itself from now on" in s.text(), 120, "them to look after themselves", 1)
        s.host(f"click {FOUNDER} me {PAGE} {{}}")
        page = wait(lambda: next((json.loads(h["Data"]) for h in s.host("heard " + FOUNDER) if h.get("Click") == PAGE), None), 15, "an answer", .2)
        assert page["Runs"] == "on", page
        print("PASS they look after themselves from now on", flush=True)
        who, seen = s.host("people")[0]["Id"], set()

        def busy():
            for p in s.host("people"):
                doing = p["Now"]["activity"] or ""
                if doing not in seen and re.match("Getting|Bringing|Fetch|Felling|Cutting|Picking|Gathering|Digging|Making|Building|Levelling", doing):
                    seen.add(doing)
                    print(f"  {p['Name']}: {doing}", flush=True)
            s.healthy()
            return s.host(f"estate {FOUNDER} {who} {{}}")["Reply"]["Places"]
        places = wait(busy, 1500, "the first building of their own", 4)
        print(f"PASS they build by themselves: {[p['Plan'] for p in places]}", flush=True)
        assert s.host("chest " + spot(before["Private"])) == before["Chest"], "Somebody was at the player's own chest."
        print("PASS the player's own chest is untouched", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    make(sys.argv[1], sys.argv[3]) if sys.argv[2] == "make" else go(sys.argv[1], sys.argv[2])

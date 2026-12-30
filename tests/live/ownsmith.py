"""#897: in a village that a player founded, a smith forges the tool that nobody has, without a word from anybody.

    python -B tests/live/ownsmith.py <engine folder> <saved world> [hours]    # a world that ownvillage.py left behind: its Saves, ModData and village.json

There is copper and charcoal in the village, and no pickaxe. The founder hires a smith and says nothing more. The village puts up a smithy, the smith moves in and forges a pickaxe.
"""
import json
from pathlib import Path
import shutil
import sys
import time

from newcomers import World
from ownvillage import hiring
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/ownsmith", 48256
COPPER, COAL = 60, 32


def main(engine, saved, hours=48):
    hours, s, saved = float(hours), World(engine, HOME, PORT), Path(saved)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    for part in ("Saves", "ModData"):
        shutil.copytree(saved / part, s.data / part, dirs_exist_ok=True)
    x, y, z = json.loads((saved / "village.json").read_text("utf-8"))["Middle"]
    clock = lambda: s.host("hour")  # noqa: E731
    area = f"{x - 48},{y - 12},{z - 48} {x + 48},{y + 16},{z + 48}"
    try:
        s.start()
        ground = lambda i, j: s.host(f"lay {i},{j} 0 1")[0][0] + 1  # noqa: E731
        s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        wait(lambda: s.host("people"), 60, "the people", 1)
        find = lambda what: s.host(f"find {area} {what}")  # noqa: E731
        chests = find("chest-")
        for c in chests:
            for kind in ("pickaxe-", "nugget-", "metalbit-", "charcoal"):
                s.host(f"take {c} {kind}")
        assert not any(k.startswith("pickaxe-") for p in s.host("people") for k in p["Pack"] or {}), "Somebody still carries a pickaxe"
        store = x - 12, ground(x - 12, z - 8), z - 8
        s.host(f"set game:chest-south {spot(store)} {spot(store)}")
        s.host(f"fill {spot(store)} nugget-nativecopper:{COPPER} charcoal:{COAL} log-placed-oak-ud:48 firewood:8 stick:4")
        began = clock()
        smith = hiring(s, x, z, ground)("bera", "smith", (x - 9, ground(x - 9, z + 8), z + 8))
        s.host(f"move {FOUNDER} {x + 2},{ground(x + 2, z - 4) + 1},{z - 4}", 60)
        last = {}

        def look():
            s.healthy()
            for p in s.host("people"):
                now = p["Now"]["activity"] or "", p["Now"]["lacking"] or ""
                if last.get(p["Id"]) != now and (p["Id"] == smith or "smith" in " ".join(now).lower()):
                    print(f"  {clock() - began:5.1f} h  {p['Name']}: {now[0]}" + (f" ({now[1]})" if now[1] and now[1] != now[0] else ""), flush=True)
                last[p["Id"]] = now

        def until(done, words):
            while not (got := done()):
                look()
                assert clock() - began < hours, f"After {hours} hours: {words} is still missing. {last.get(smith)}"
                time.sleep(3)
            print(f"PASS after {clock() - began:.1f} hours {words}: {got}", flush=True)
            return got

        until(lambda: any("smithy" in p["Plan"] for p in s.host(f"estate {FOUNDER} {smith} {{}}")["Reply"]["Places"]), "the village plans a smithy")
        until(lambda: find("forge") and find("anvil-") and find("ingotmold-"), "the smithy stands")
        until(lambda: (last.get(smith) or ("",))[0].startswith("Forging a copper pickaxe"), "the smith forges a pickaxe without being asked")
        until(lambda: [c for c in find("chest-") if any(k.startswith("pickaxe-copper") for k in s.host(f"chest {c}"))], "a pickaxe lies in a chest")
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

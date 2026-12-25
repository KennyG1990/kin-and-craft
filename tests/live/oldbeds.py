"""Live trial: whoever has moved into a house takes along the bed that stood under the open sky (#452).

    python -B tests/live/oldbeds.py <folder with SocietySim.Cli.dll> <saved world> [house]

In the saved world everybody of a camp sleeps in a house, and their first beds still stand around the fire. They have to take them up and
put them into the chest. The server ends while somebody carries one. A bed that a player has put beside them stays where it is. With the
word house the trial goes on until those beds stand in the next house.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/oldbeds", 47930


def main(engine, saved, house=""):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": %s}' % ("true" if house else "false"), "utf-8")  # Without newcomers nobody builds ahead.
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        def begin():
            s.start()
            s.host("peace")
            s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
            s.host(f"mode {FOUNDER} Spectator")
            s.do("time calendarspeedmul 0.5", "0.5")
            s.do("time set 8", "time set")
            at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
            visit(s, at)
            return at
        at = begin()
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"

        def beds():
            """Those under the open sky, and those under a roof."""
            stands = {tuple(int(n) for n in k.split(",")): v for k, v in s.host(f"cells {area} bed-.*-head-|slantedroofing").items()}
            roofs = {(a, c, b) for (a, b, c), v in stands.items() if v.startswith("slanted")}
            all_of_them = [p for p, v in stands.items() if v.startswith("bed-")]
            inside = {p for p in all_of_them if any((p[0], p[2], p[1] + up) in roofs for up in range(2, 9))}
            return set(all_of_them) - inside, inside
        stock = lambda: sum(n for code, n in s.host(f"chests {area}").items() if code.startswith("bed-hay-head"))  # noqa: E731
        old, inside = beds()
        chest = stock()
        assert old, "No bed stands under the open sky, so this world shows nothing."
        # A bed of a player, close to theirs, on ground as high as that.
        ox, oy, oz = min(old)
        free = next((a, b) for a in range(ox - 4, ox + 5) for b in range(oz - 4, oz + 5)
                    if all(s.host(f"cells {a},{oy},{c} {a},{oy + 1},{c}") == {} and s.host(f"cells {a},{oy - 1},{c} {a},{oy - 1},{c} soil|forest|sand|gravel") for c in (b, b - 1)))
        theirs = (free[0], oy, free[1])
        s.host("set bed-hay-head-north %d,%d,%d %d,%d,%d" % (theirs * 2))
        s.host("set bed-hay-feet-north %d,%d,%d %d,%d,%d" % ((theirs[0], oy, theirs[2] - 1) * 2))
        settled(s, at)
        assert theirs in beds()[0], "The bed of the player does not stand."
        print(f"{len(near(s, at))} people sleep in {len(inside)} beds indoors. {len(old)} old beds stand outside, and one of a player at {theirs}. In the chests: {chest}", flush=True)
        steps, began, again = {}, time.monotonic(), True

        def look():
            nonlocal again
            for p in near(s, at):
                now = p["Now"]["activity"] or ""
                if steps.get(p["Name"]) != now:
                    steps[p["Name"]] = now
                    if re.search("bed", now):
                        print(f"  {time.monotonic() - began:4.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                if again and "bed-hay-head-north" in str(p["Pack"]):
                    again = False
                    left = beds()[0] - {theirs}
                    s.stop()
                    begin()
                    settled(s, at)
                    print(f"PASS a restart while {p['Name']} carries one, {len(left)} were still outside", flush=True)
                    return False
            s.healthy()
            return not beds()[0] - {theirs}
        wait(look, 600, "the old beds to be taken inside", 2)
        took = time.monotonic() - began
        # The last one is still on its way to the chest.
        carried = lambda: sum((p["Pack"] or {}).get("bed-hay-head-north", 0) for p in near(s, at))  # noqa: E731
        wait(lambda: carried() == 0, 90, "the last bed to be put away", 2)
        outside, now = beds()
        assert outside == {theirs}, outside
        assert stock() + len(now) == chest + len(inside) + len(old), (chest, stock(), len(inside), len(now), len(old))
        assert not again, "Nobody carried a bed when somebody looked, so the restart is not shown."
        print(f"PASS after {took:.0f} s no old bed stands outside, all {len(old)} are in the chests, and the bed of the player still stands", flush=True)
        # A player puts a bed of hay where somebody of the camp slept. It looks the same, and it is not theirs.
        spot = next((p for p in sorted(old) if all(s.host(f"cells {p[0]},{p[1]},{c} {p[0]},{p[1] + 1},{c}") == {} and s.host(f"cells {p[0]},{p[1] - 1},{c} {p[0]},{p[1] - 1},{c}") for c in (p[2], p[2] - 1))), None)
        assert spot, ("No old place has room for a bed of the player.", old)
        s.host("set bed-hay-head-north %d,%d,%d %d,%d,%d" % (spot * 2))
        s.host("set bed-hay-feet-north %d,%d,%d %d,%d,%d" % ((spot[0], spot[1], spot[2] - 1) * 2))
        end = time.monotonic() + 100  # It took them less than a minute to come for the old ones.
        while time.monotonic() < end:
            s.healthy()
            assert spot in beds()[0], "They took the bed of a player, because one of theirs stood there before."
            time.sleep(5)
        print(f"PASS a bed that a player puts where one of theirs stood is still there after 100 s, at {spot}", flush=True)
        if house:
            wait(lambda: s.healthy() or len(beds()[1]) >= len(inside) + 2, 3000, "the next house", 10)
            print(f"PASS after {(time.monotonic() - began) / 60:.0f} minutes the next house has two of them. In the chests: {stock()}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

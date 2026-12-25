"""Live trial: a family whose house has no space for another room gets a larger house, and leaves the old one to others (#453).

    python -B tests/live/larger.py <folder with SocietySim.Cli.dll> <saved world> [gap]

In the saved world a couple of a camp wants a child and has no bed for it, and there is no ground beside their house for another room.
Nobody gives an order. With "gap" there is a gap in the ridge beside the camp, and ground enough behind it. Then it has to build a house for all of them, and the two
have to sleep in it. Without it, the only ground that is left lies behind a ridge where nobody can walk to. Then the camp must not plan
anything there (#466), and when it had such a plan already it has to give it up.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/larger", 47934


def main(engine, saved, gap=None):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "DaysToBirth": 3}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time calendarspeedmul 0.5", "0.5")
        s.do("time set 8", "time set")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        assert near(s, at)[0]["Village"]
        before = len(s.text().splitlines())
        seen, news, last, began = set(), [], {}, time.monotonic()

        def houses():
            beds = {tuple(int(n) for n in k.split(",")): h for v in s.host("homes") for k, h in v["Beds"].items()}
            homes = {}
            for p in near(s, at):
                if p["Home"]:
                    x, y, z = (int(n) for n in p["Home"].split(","))
                    homes[p["Name"]] = beds.get((MIDDLE + x, y, MIDDLE + z), 0)
            return homes, beds

        def look(what):
            for line in s.text().splitlines():
                if "Village: " in line and "HOST" not in line and "Verbose" not in line and line not in seen:
                    seen.add(line)
                    news.append(line.split("Village: ")[-1])
                    print(f"  > {(time.monotonic() - began) / 60:.1f} min  {news[-1][:170]}", flush=True)
            for p in near(s, at):
                now = (p["Now"]["activity"], p["Now"]["lacking"])
                if p["Now"]["trade"] == "Builder" and last.get(p["Name"]) != now and re.search("room|house|material|place", str(now)):
                    print(f"    {(time.monotonic() - began) / 60:.1f} min  {p['Name']}: {now}", flush=True)
                last[p["Name"]] = now
            s.healthy()
            return next((n for n in news if re.search(what, n)), None)
        def shut():
            """Whoever says that nobody gets to the building site (#466)."""
            return [(n, v[1]) for n, v in last.items() if "building site" in str(v[1]) and "out of reach" in str(v[1])]
        if gap:
            # A gap in the ridge, as wide as a road, with level ground in it.
            x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
            for high in range(y, y + 40, 4):
                s.host(f"set air {x + 11},{high},{z - 25} {x + 23},{high + 3},{z - 19}")
            s.host(f"set game:soil-medium-normal {x + 11},{y - 1},{z - 25} {x + 23},{y - 1},{z - 19}")
        look("^$")
        if shut():
            print(f"Here is a house that nobody gets to: {shut()}", flush=True)
            s.do("time calendarspeedmul 4", "4")
            gone = wait(lambda: look(r"gives up a house at .*, because nobody gets there"), 600, "the camp to give it up", 2)
            print(f"PASS {gone}", flush=True)
            s.do("time calendarspeedmul 0.5", "0.5")
        start = houses()
        print("Who sleeps where:", start[0], flush=True)
        s.do("time calendarspeedmul 4", "4")  # They look at it again a quarter of a day later, and by day.
        house = wait(lambda: look(r"wants? a house for .*, because no room can be added"), 1500, "a family to want a house for all of them", 2)
        s.do("time calendarspeedmul 0.5", "0.5")
        print(f"PASS there is no space for a room, so {house}", flush=True)
        pair = [n for n in start[0] if n in house]
        assert len(pair) == 2, (pair, house)
        def thought():
            """Either the builder begins, or the log says that there is no place."""
            look("^$")
            none = re.search(r"No place for a house for[^\n]*", "\n".join(s.text().splitlines()[before:]))
            return none[0] if none else next((f"{n} begins: {v[0]}" for n, v in last.items() if re.search("Levelling the ground for the house|Building the house|Worked on the house", v[0] or "")), None)
        said = wait(thought, 300, "the builder to look for a place", 2)
        print(f"PASS {said[:200]}", flush=True)
        if said.startswith("No place"):
            assert not gap, "There is ground enough behind the gap."
            does, end = {}, time.monotonic() + 420
            while time.monotonic() < end:
                look("^$")
                assert not shut(), shut()
                for n, v in last.items():
                    does.setdefault(n, set()).add(re.sub(r"[\d-]+", "#", v[0] or ""))
                time.sleep(3)
            busy = {n: len(d) for n, d in does.items()}
            assert sum(n > 4 for n in busy.values()) >= len(busy) - 1, does
            print(f"PASS nobody can walk to any other ground, so they stay where they are and go on with their work: {busy}", flush=True)
            s.healthy()
            return
        most = max(start[1].values())
        wait(lambda: look("^$") or shut() or max(houses()[1].values()) > most, 6000, "the larger house", 5)
        assert not shut(), shut()
        homes, beds = wait(lambda: look("^$") or ((h := houses()) and h[0].get(pair[0]) == h[0].get(pair[1]) and h[0].get(pair[0], 0) > most and h), 900, "the two to move in", 5)
        print(f"PASS after {(time.monotonic() - began) / 60:.0f} minutes {pair} live in house {homes[pair[0]]} with {sum(h == homes[pair[0]] for h in beds.values())} beds. Everybody: {homes}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

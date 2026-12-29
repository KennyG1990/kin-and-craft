"""#703: people of a camp at the sea close off a bay with a wall and a gate, block by block, and mend it.

    python -B tests/live/pondcrew.py <engine folder> <bays.json of a whole run of fishpond.py> [which bay]

The coast of fishpond.py. A camp begins on the shore beside the bay and has the stones, reeds and boards for the work in its chest. It looks for the bay itself, thinks out the wall, and the
builder puts it up from the shore. Then the gate has to see the whole pond. At the end a block of the wall goes, as in a storm, and they put another one there.
"""
import json
import math
import sys
import time
from pathlib import Path

import fishpond  # First, because server.py puts scripts/ in front, and there is another fishpond.py.
from fishpond import Coast
from camps import near
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

fishpond.HOME, fishpond.PORT = ROOT / "run/pondcrew", 48218


def main(engine, file, which=None):
    bays = sorted(json.loads(Path(file).read_text("utf-8")), key=lambda b: len(b["wall"]) / b["volume"])
    # Villagers reach three blocks down into the water, and no further.
    bays = [b for b in bays if max(deep for _, _, deep in b["deep"]) <= 3] if which is None else [bays[int(which)]]
    s = Coast(engine, 4711)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    spot = lambda p: ",".join(str(int(v)) for v in p)  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (bays[0]["gate"][0], bays[0]["top"] + 30, bays[0]["gate"][1]), "admin")
        s.host(f"mode {FOUNDER} Creative")
        s.host("peace")
        s.host("rain 0")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        # The first bay with level, dry land for the camp close to the wall. Not every coast has some.
        for known in bays:
            (gx, gz), top = known["gate"], known["top"]
            s.host(f"load {gx - 80},{gz - 80} {gx + 80},{gz + 80}", 240)
            land = s.host(f"lay {gx},{gz} 44 1")
            high = {(gx - 44 + i, gz - 44 + j): h for j, row in enumerate(land) for i, h in enumerate(row) if h is not None}
            ends = [known["wall"][0], known["wall"][-1]]

            def level(c):
                around = [high.get((c[0] + i, c[1] + j)) for i in range(-4, 5) for j in range(-4, 5)]
                return None not in around and min(around) >= top and max(around) - min(around) <= 3
            places = sorted((c for c in high if min(math.dist(c, e) for e in ends) >= 9 and level(c)), key=lambda c: min(math.dist(c, e) for e in ends))
            print(f"  The bay of {known['volume']} blocks at {gx},{gz}: {len(places)} places for a camp", flush=True)
            if places:
                break
        assert places, "There is no level land beside any of these bays."
        x, z = places[0]
        camp = s.host(f"camp {x},{high[x, z] + 1},{z}")
        assert camp, "Nobody can live there."
        x, y, z = camp["Fire"]
        home = (x - MIDDLE, y, z - MIDDLE)
        print(f"PASS {camp['Name']} begins at {x},{y},{z} with {camp['People']} people, {math.dist((x, z), (gx, gz)):.0f} blocks from the gate", flush=True)
        s.host(f"move {FOUNDER} {gx},{known['top'] + 14},{gz}", 60)
        people = wait(lambda: (all_ := near(s, home, 60)) and len(all_) >= camp["People"] and all_, 60, "everybody to be there")
        print("  " + ", ".join(f"{p['Name']} ({p['Now'].get('trade')})" for p in people), flush=True)
        s.host(f"fill {spot(camp['Trunk'])} stone-granite:384 cattailtops:18 plank-oak:12 stick:12 log-placed-oak-ud:4", 30)
        print(f"  In their chest: {s.host('chest ' + spot(camp['Trunk']))}", flush=True)

        heard = []

        def thinks():
            answer = s.host(f"wantpond {x},{z}", 30)
            if answer not in heard:
                heard.append(answer)
                print(f"  Do they think of a pond? {answer}", flush=True)
            return answer is True
        wait(thinks, 90, "them to want a pond", 3)
        said = wait(lambda: next((line for line in s.text().splitlines() if "fishpond" in line and "Village:" in line), None), 60, "them to think of a pond", 1)
        assert "begins a fishpond" in said, said
        print("PASS " + said.split("Village: ")[1].strip(), flush=True)
        began, last, seen, crew = time.monotonic(), None, None, set()
        while True:
            open_ = [b for b in s.host("works") if b["Plan"] == "fishpond"]
            if not open_:
                break
            left = open_[0]["Left"]
            now = time.monotonic() - began
            folk = near(s, home, 90)
            if left != last or seen is None or now - seen > 60:
                seen, last = now, left if left != last else last
                print(f"  {now:5.0f} s  {left} parts missing. " + "; ".join(f"{p['Name']} at {p['X']:.0f},{p['Y']:.0f},{p['Z']:.0f}: {p['Now'].get('activity')} {p['Now'].get('lacking') or ''}".strip() for p in folk), flush=True)
            crew |= {p["Name"] for p in folk if "fishpond" in (p["Now"].get("activity") or "")}
            assert now < 2400, "It takes them too long."
            time.sleep(3)
        print(f"PASS after {time.monotonic() - began:.0f} s all of it stands. {', '.join(sorted(crew))} worked at it", flush=True)

        gate = s.host(f"find {gx - 60},{known['top']},{gz - 60} {gx + 60},{known['top']},{gz + 60} makaha")
        assert len(gate) == 1, gate
        pond = wait(lambda: (p := s.host("pond " + gate[0])) and p["Volume"] > 0 and p, 60, "the gate to see the pond", 1)
        assert pond["Problem"] == "", pond
        print(f"PASS the gate at {gate[0]} sees a pond of {pond['Volume']} blocks. The water deepest {pond.get('Deepest')}", flush=True)

        # A block goes, as in a storm.
        wall = [tuple(int(v) for v in c.split(",")) for c in s.host(f"find {gx - 60},{known['top']},{gz - 60} {gx + 60},{known['top']},{gz + 60} kuapa")]
        g = [int(v) for v in gate[0].split(",")]
        hole = max(wall, key=lambda c: math.dist(c, g))
        s.host(f"set air {spot(hole)} {spot(hole)}")
        s.host(f"notice {spot(hole)}")
        wait(lambda: s.host("pond " + gate[0])["Problem"] == "open", 60, "the gate to see the hole", 1)
        began = time.monotonic()
        wait(lambda: s.host("pond " + gate[0])["Problem"] == "", 900, "them to mend it", 3)
        print(f"PASS they mend a hole at {spot(hole)} within {time.monotonic() - began:.0f} s", flush=True)
        s.healthy()
        print("PASS people of a camp build a fishpond and look after it", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")  # The gate is called mākāhā.
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

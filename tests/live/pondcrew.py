"""#703: people of a camp at the sea close off a bay with a wall and a gate, block by block, and mend it.

    python -B tests/live/pondcrew.py <engine folder> <bays.json of a whole run of fishpond.py> [which bay] [two|away|shore]

With "two" only a builder and an arborist live there. Nobody else can fish. With "away" everybody leaves while they mend the wall, and the land is unloaded for two and a half days (#841).
With "shore" somebody digs through the natural shore, far from the wall, and they close that hole too. Then comes one that is too wide, and after three days they give the pond up (#844).

The coast of fishpond.py. A camp begins on the shore beside the bay and has the stones, reeds and boards for the work in its chest. It looks for the bay itself, thinks out the wall, and the
builder puts it up from the shore. Then the gate has to see the whole pond. A block of the wall goes, as in a storm, and they put another one there.

Then the sea stocks the pond, faster than usual, and there is nothing else to eat. Somebody makes a net, goes to the gate with the tide and brings home fish, although the server is killed
meanwhile. The cook makes a meal of them, and they fish on another day, too. When weed has filled the gate somebody clears it.
"""
import json
import math
import re
import sys
import time
from pathlib import Path

import fishpond  # First, because server.py puts scripts/ in front, and there is another fishpond.py.
from fishpond import Coast
from camps import near
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

fishpond.HOME, fishpond.PORT = ROOT / "run/pondcrew", 48044
FOOD = ("fruit-", "mushroom-", "bread-", "redmeat", "bushmeat", "poultry", "fish-", "vegetable", "grain", "legume", "dough", "flour")


STEP = "I cannot get to the next block to stand on"  # #876. It goes on by itself a moment later. More than twice is another matter.
MOST = {}


def settings(s, clogging):
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text(json.dumps({"Villages": 1, "Newcomers": False, "Children": False, **MOST,
                                                                 "Fishponds": {"Fry": 8, "Growth": 8, "Algae": 4, "Clogging": clogging}}), "utf-8")


def fishers(s, camp, gate, home):
    """They live from the pond."""
    x, y, z = camp["Fire"]
    area = f"{x - 40},{y - 16},{z - 40} {x + 40},{y + 16},{z + 40}"
    pond = lambda: s.host("pond " + gate)  # noqa: E731
    told, began = {}, time.monotonic()

    def look():
        folk = near(s, home, 90)
        for p in folk:
            a = p["Now"].get("activity") or ""
            if told.get(p["Name"]) != a and re.search("net|pond|fish|Fish|Roast|stew|fire|rope|could not|is full|meat", a):
                print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {a} {p['Pack'] or ''}", flush=True)
            told[p["Name"]] = a
        s.healthy(STEP)
        return folk

    def a_day():
        s.do("time add 24 hours", "")
        s.host("fed 80")  # Nobody starves while the days fly by.
        return wait(lambda: (k := pond())["Behind"] < 1 and k, 90, "a day to go by", .5)

    def hungry():
        s.do("time set 8", "time set")
        for c in s.host(f"find {area} chest-") + s.host(f"find {area} trunk-"):
            for kind in FOOD:
                s.host(f"take {c} {kind}")
        s.host("fed 45")

    def goes(ready, what, busy="net|pond|rope"):
        """Until this happens, with the hours between the tides left out."""
        end, idle, hours = time.monotonic() + 1500, time.monotonic(), 0
        while time.monotonic() < end:
            folk = look()
            if found := ready(folk):
                return found
            if pond()["Gather"] or any(re.search(busy, p["Now"].get("activity") or "") for p in folk):
                idle = time.monotonic()
            if time.monotonic() - idle > 25:
                hours += 1
                s.do("time set 8" if hours % 9 == 0 else "time add 1 hours", "")
                idle = time.monotonic()
            time.sleep(1.5)
        raise TimeoutError(f"Waited for {what}. {told}")
    fishing = lambda folk: next((p for p in folk if p["Now"].get("activity") == "Fishing in our pond" and (p["Pack"] or {}).get("fish-raw")), None)  # noqa: E731
    stored = lambda: s.host(f"chests {area}")  # noqa: E731

    for day in range(1, 61):
        know = a_day()
        if know["Grown"] >= 20:
            break
    assert know["Grown"] >= 20 and not know["Problem"], know
    print(f"PASS after {day} days there are {know['Count']:.0f} fish in the pond, {know['Grown']:.0f} of them grown", flush=True)
    hungry()
    who = goes(fishing, "somebody to fish")
    assert not MOST or camp["People"] == 2 and who["Now"].get("trade") == "Arborist", (camp, who["Now"].get("trade"))
    print(f"PASS {who['Name']} ({who['Now'].get('trade')}) fishes in the pond and has {who['Pack']}", flush=True)
    s.do("autosavenow", "")
    time.sleep(3)
    s.kill()
    settings(s, 10)
    s.start()
    s.join(FOUNDER, (int(gate.split(",")[0]), int(gate.split(",")[1]) + 14, int(gate.split(",")[2])), "admin")
    s.host(f"mode {FOUNDER} Creative")
    s.host("peace")
    s.host("rain 0")
    s.do("time calendarspeedmul 0.5", "0.5")
    had = who["Pack"]["fish-raw"]
    ate = goes(lambda folk: (c := stored()).get("dipnet") and not any("dipnet" in (p["Pack"] or {}) for p in folk) and (c.get("fish-raw", 0) + c.get("fish-cooked", 0) >= had or None) and c, "the fish to be at home", "net|pond|fish")
    print(f"PASS after the server was killed the net is back and there are {ate.get('fish-raw', 0) + ate.get('fish-cooked', 0)} pieces of fish at home, {had} or more", flush=True)
    meal = goes(lambda folk: next((a for p in folk if re.search("Roasting fish|Cooking a stew", a := p["Now"].get("activity") or "")), None), "the cook to make a meal of it", ".")
    print(f"PASS they make a meal of the fish: {meal}", flush=True)
    a_day()
    hungry()
    who = goes(fishing, "somebody to fish on another day")
    print(f"PASS {who['Name']} fishes on another day, too. {pond()['Grown']:.0f} grown fish are left", flush=True)
    for day in range(1, 31):
        know = a_day()
        if know["Clog"] >= .9:
            break
    s.do("time set 8", "time set")
    full = know["Clog"]
    know = goes(lambda folk: (k := pond())["Clog"] < full / 2 and k, "somebody to clear the gate", ".")
    print(f"PASS weed had filled the gate to {full:.2f}, and somebody cleared it to {know['Clog']:.2f}", flush=True)


def pull(s, gate, hole):
    """A block goes, and the sea comes in, as after a storm."""
    s.host(f"set air {hole} {hole}")
    s.host(f"set saltwater-still-7 {hole} {hole}")
    s.host(f"notice {hole}")
    wait(lambda: s.host("pond " + gate)["Problem"] == "open", 60, "the gate to see the hole", 1)


def away(s, gate, home, land, hole):
    """Nobody is near for seventy hours, in the middle of their work. Then it is morning, and one more block is gone."""
    x, y, z = (int(v) for v in gate.split(","))
    mends = lambda: [b for b in s.host("works") if b["Plan"] == "fishpond"]  # noqa: E731
    wait(mends, 600, "them to begin to mend it", .3)
    s.host(f"move {FOUNDER} {x + 6000},180,{z}", 120)

    def gone():
        s.host("unload {},{} {},{}".format(*land))
        return not s.host(f"ready {x},{z} 8")
    wait(gone, 120, "the land to be unloaded", 2)
    for hours in 10 * [6] + [10]:
        s.do(f"time add {hours} hours", "")
        time.sleep(3)
        assert not s.host(f"ready {x},{z} 8"), "Somebody has loaded the land again."
    assert len(mends()) == 1 and "gives up its fishpond" not in s.text(), "They have forgotten their pond."
    print("PASS after seventy hours without anybody near it is still their pond, and they have not given it up", flush=True)
    s.host(f"move {FOUNDER} {x},{y + 14},{z}", 120)
    s.host("load {},{} {},{}".format(*land), 240)
    s.host("fed 80")
    if s.host(f"find {hole} {hole} kuapa"):  # Somebody had put it there just before they left.
        pull(s, gate, hole)
    began, told = time.monotonic(), [0]

    def closed():
        if (now := time.monotonic() - began) >= told[0]:  # What they do meanwhile.
            told[0] += 45
            print(f"  {now:4.0f} s  hour {s.host('hour'):.1f}, {[b['Left'] for b in mends()]} parts open. " + "; ".join(
                f"{p['Name']} at {p['X']:.0f},{p['Y']:.0f},{p['Z']:.0f}: {p['Now'].get('activity')} {p['Now'].get('lacking') or ''}".strip() for p in near(s, home, 120)), flush=True)
        return (p := s.host("pond " + gate)) not in ("nothing", None) and p["Problem"] == "" and not mends()
    wait(closed, 900, "them to mend it after that", 3)
    print("PASS they come back and close the hole", flush=True)


def dig(s, gate, wide, deep, walls=()):
    """A channel through the natural shore, from the pond to the open sea, where the land between them is the thinnest. Says which blocks that were."""
    gx, _, gz = (int(v) for v in gate.split(","))
    far = 60
    seen = s.host(f"coast {gx},{gz} {far}", 60)
    top, depth = seen["Top"], {(gx - far + i, gz - far + j): d for j, row in enumerate(seen["Rows"]) for i, d in enumerate(row)}
    along = s.host(f"cells {gate} {gate} makaha")
    along = next(iter(along.values())).endswith(("north", "south")) if along else True
    shut = {(gx, gz)} | {tuple(w[::2]) for w in walls}

    def water(c):
        """All water that hangs together with this place."""
        found, todo = {c}, [c]
        while todo:
            a, b = todo.pop()
            for n in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
                if n not in found and n not in shut and (depth.get(n) or 0) > 0:
                    found.add(n)
                    todo.append(n)
        return found
    beside = [(gx, gz + 1), (gx, gz - 1)] if along else [(gx + 1, gz), (gx - 1, gz)]
    pond, sea = sorted((water(c) for c in beside), key=len)
    assert pond.isdisjoint(sea) and len(pond) < 500, (len(pond), len(sea))
    ways = []
    for a, b in pond:
        for u, v in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            way = []
            for n in range(1, 48):
                c = a + u * n, b + v * n
                if c in sea:
                    ways.append((len(way), way, (v, u)))
                    break
                if c in pond or c in shut or depth.get(c) not in (0, -1):
                    break
                way.append(c)
    ways = [w for w in ways if w[0] and all(abs(a - p) + abs(b - q) >= 4 for a, b in w[1] for p, q in shut)]
    assert ways, "The shore is too wide everywhere."
    _, way, (u, v) = min(ways)
    cells = {(a + u * n, b + v * n) for a, b in way for n in range(-(wide // 2), wide - wide // 2)} - pond - sea
    for a, b in cells:
        s.host(f"set air {a},{top - deep + 1},{b} {a},{top + 6},{b}")
        s.host(f"set saltwater-still-7 {a},{top - deep + 1},{b} {a},{top},{b}")
    s.host(f"notice {way[0][0]},{top},{way[0][1]}")
    return way, cells, top


def shore(s, gate, walls):
    """The natural shore has a hole."""
    pond = lambda: s.host("pond " + gate)  # noqa: E731
    way, _, top = dig(s, gate, 1, 1, walls)
    hole = wait(lambda: (p := pond())["Problem"] == "open" and p, 90, "the gate to see that the shore is open", 1)
    print(f"  A channel of {len(way)} blocks through the shore at {way[0][0]},{top},{way[0][1]}. The gate names {hole['Where']}", flush=True)
    began = time.monotonic()

    def told(what, but=STEP):
        s.healthy(but)
        assert s.text().count("suspended: " + STEP) <= 2, "The builder stops again and again."
        return next((line.split("Village: ")[1].strip() for line in s.text().splitlines() if "Village:" in line and what in line), None)
    said = wait(lambda: told("closes a hole in the shore"), 400, "them to begin to close it", 2)
    print(f"  after {time.monotonic() - began:.0f} s: {said}", flush=True)
    wait(lambda: s.healthy(STEP) is None and pond()["Problem"] == "" and not [b for b in s.host("works") if b["Plan"] == "fishpond"], 900, "them to close the hole", 3)
    assert not told("gives up its fishpond"), told("gives up its fishpond")
    print(f"PASS they close the hole in the natural shore within {time.monotonic() - began:.0f} s", flush=True)

    dig(s, gate, 7, 3, walls)
    wait(lambda: pond()["Problem"] in ("open", "wide"), 90, "the gate to see that the shore is open", 1)
    began, days = time.monotonic(), 0
    cut = STEP, "No route to the work area"  # Whoever was at work behind the shore stands on the other side of the water now. They climb out by themselves.
    while not told("gives up its fishpond", cut):
        s.healthy(cut)
        assert time.monotonic() - began < 900 and days < 12, "They never give it up."
        time.sleep(25)
        s.do("time add 24 hours", "")
        s.do("time set 9", "time set")
        s.host("fed 80")
        days += 1
    tries = sum("cannot close the hole" in line for line in s.text().splitlines())
    assert tries >= 2, tries
    print(f"PASS one that is too wide stays open. After {tries} tries and {days} days: {told('gives up its fishpond', cut)}", flush=True)


def main(engine, file, which=None, leave=False, digs=False):
    bays = sorted(json.loads(Path(file).read_text("utf-8")), key=lambda b: len(b["wall"]) / b["volume"])
    # Villagers reach three blocks down into the water, and no further.
    bays = [b for b in bays if max(deep for _, _, deep in b["deep"]) <= 3] if which is None else [bays[int(which)]]
    s = Coast(engine, 4711)
    settings(s, .3)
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

        wall = [tuple(int(v) for v in c.split(",")) for c in s.host(f"find {gx - 60},{known['top']},{gz - 60} {gx + 60},{known['top']},{gz + 60} kuapa")]
        g = [int(v) for v in gate[0].split(",")]
        hole = max(wall, key=lambda c: math.dist(c, g))
        pull(s, gate[0], spot(hole))
        if leave:
            away(s, gate[0], home, (gx - 80, gz - 80, gx + 80, gz + 80), spot(hole))
            s.healthy()
            return
        began = time.monotonic()
        wait(lambda: s.host("pond " + gate[0])["Problem"] == "", 900, "them to mend it", 3)
        print(f"PASS they mend a hole at {spot(hole)} within {time.monotonic() - began:.0f} s", flush=True)
        if digs:
            shore(s, gate[0], wall)
            s.healthy()
            return
        fishers(s, camp, gate[0], home)
        s.healthy(STEP)
        print("PASS people of a camp build a fishpond, live from it and look after it", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")  # The gate is called mākāhā.
    words = [w for w in sys.argv[2:] if w not in ("two", "away", "shore")]
    if "two" in sys.argv:
        MOST["MostVillagers"] = 2
    main(Path(sys.argv[1]).resolve(), *words, leave="away" in sys.argv, digs="shore" in sys.argv)

"""#698, #699: closes off natural bays at a coast, and the gate has to know what it has.

    python -B tests/live/fishpond.py <engine folder> [seed]

A world of its own with more sea. The trial looks for bays that a straight wall can close, builds the wall with a gate in it, and asks the gate. Then it takes out one block of each wall, and the gate
has to name exactly that place. In one of the ponds the weeks go by: fish come in and grow, a player catches some with a net, the server is killed, and it is still the same pond. A second gate
belongs to the same pond. Through a hole the fish go back to the sea.
"""
import json
import re
import sys
import time
from collections import deque
from pathlib import Path

from newcomers import MIDDLE
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/fishpond", 48210
FAR = 128


class Coast(Server):
    def __init__(self, engine, seed):
        super().__init__(engine, HOME, PORT)
        file = self.data / "serverconfig.json"
        config = json.loads(file.read_text("utf-8-sig"))
        config["WorldConfig"].update(WorldName="A coast", Seed=seed, PlayStyle="surviveandbuild", PlayStyleLangCode="surviveandbuild-bands", WorldType="standard")
        config["WorldConfig"].setdefault("WorldConfiguration", {}).update(landcover="0.5", oceanscale="0.5")
        file.write_text(json.dumps(config, indent=2), "utf-8")


def open_sea(deep, first):
    """Whether this water goes on and on. A puddle on the far side of the wall brings no fish."""
    seen, todo = set(first), deque(first)
    while todo and len(seen) < 1500:
        x, z = todo.popleft()
        for q in ((x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1)):
            if q not in seen and (deep.get(q) or 0) > 0:
                seen.add(q)
                todo.append(q)
    return len(seen) >= 1500


def bays(rows, x0, z0):
    """Every bay that one straight wall closes off. The wall runs from land to land."""
    deep = {(x0 + i, z0 + j): d for j, row in enumerate(rows) for i, d in enumerate(row) if d is not None}
    found = []
    for along in (True, False):
        at = (lambda a, b: (a, b)) if along else (lambda a, b: (b, a))
        us, vs = (x0, z0) if along else (z0, x0)
        for v in range(vs + 3, vs + len(rows) - 3):
            u, end = us, us + len(rows)
            while u < end:
                if deep.get(at(u, v), 0) <= 0:
                    u += 1
                    continue
                start = u
                while u < end and deep.get(at(u, v), 0) > 0:
                    u += 1
                wall = [at(n, v) for n in range(start, u)]
                if not 3 <= len(wall) <= 22 or deep.get(at(start - 1, v)) != 0 or deep.get(at(u, v)) != 0 or max(deep[w] for w in wall) > 4:
                    continue
                for side in (1, -1):
                    first = [at(n, v + side) for n in range(start, u) if deep.get(at(n, v + side), 0) > 0]
                    seen, todo, closed = set(first), deque(first), True
                    while todo and closed:
                        p = todo.popleft()
                        for q in ((p[0] + 1, p[1]), (p[0] - 1, p[1]), (p[0], p[1] + 1), (p[0], p[1] - 1)):
                            d = deep.get(q)
                            if q in seen or q in wall or d == 0:
                                continue
                            if d is None or d < 0 or len(seen) > 900:
                                closed = False
                                break
                            seen.add(q)
                            todo.append(q)
                    if not closed or not seen:
                        continue
                    wide = [max(c[i] for c in seen) - min(c[i] for c in seen) + 1 for i in (0, 1)]
                    volume, most = sum(deep[c] for c in seen), max(deep[c] for c in seen)
                    # The sea has to be on the other side of the middle of the wall.
                    good = [w for w in wall if deep.get((w[0] - (0 if along else side), w[1] - (side if along else 0)), 0) > 0 and (w[0] + (0 if along else side), w[1] + (side if along else 0)) in seen]
                    out = [q for n in range(start, u) if deep.get(q := at(n, v - side), 0) > 0]
                    if max(wide) <= 30 and volume >= 60 and 2 <= most <= 6 and good and open_sea({k: d for k, d in deep.items() if k not in wall}, out):
                        found.append({"along": along, "side": side, "wall": wall, "water": seen, "volume": volume, "deepest": most, "gate": min(good, key=lambda w: abs(w[0] - wall[len(wall) // 2][0]) + abs(w[1] - wall[len(wall) // 2][1])), "deep": {w: deep[w] for w in wall}})
    # The least work for the most water, and never the same water twice.
    chosen, used = [], set()
    for b in sorted(found, key=lambda b: len(b["wall"]) / b["volume"]):
        around = {(x + i, z + j) for x, z in b["water"] | set(b["wall"]) for i in range(-2, 3) for j in range(-2, 3)}
        if not around & used:
            chosen.append(b)
            used |= b["water"] | set(b["wall"])
    return chosen


def main(engine, seed=4711, life=None):
    """life: the bays.json of a whole run before. Then only the largest one is closed off, and the weeks with fish begin at once."""
    known = max(json.loads(Path(life).read_text("utf-8")), key=lambda b: b["volume"]) if life else None
    s = Coast(engine, seed)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Creative")
        s.host("peace")
        s.host("rain 0")
        found, top = [], None
        # Outwards from the middle, until there are enough bays.
        if known:
            tuples = lambda what: [tuple(p) for p in what]  # noqa: E731
            top, (x, z) = known["top"], known["gate"]
            s.host(f"load {x - 48},{z - 48} {x + 48},{z + 48}", 180)
            found = [{**known, "wall": tuples(known["wall"]), "gate": (x, z), "deep": {(a, c): d for a, c, d in known["deep"]}, "water": set(tuples(known["water"])), "deepest": 0}]
        for ring in range(0 if known else 6):
            for i in range(-ring, ring + 1):
                for j in range(-ring, ring + 1):
                    if max(abs(i), abs(j)) != ring or len(found) >= 10:
                        continue
                    x, z = MIDDLE + i * 224, MIDDLE + j * 224
                    s.host(f"load {x - FAR},{z - FAR} {x + FAR},{z + FAR}", 180)
                    coast = s.host(f"coast {x},{z} {FAR - 8}", 60)
                    top = coast["Top"]
                    new = bays(coast["Rows"], x - FAR + 8, z - FAR + 8)
                    sea = sum(d is not None and d > 0 for r in coast["Rows"] for d in r) / len(coast["Rows"]) ** 2
                    print(f"  At {x},{z} {sea:.0%} is sea, with {len(new)} bays", flush=True)
                    found += [b for b in new if not any(b["wall"][0] == o["wall"][0] for o in found)][:4]
        assert known or len(found) >= 4, f"Only {len(found)} bays. Another seed may have more."
        print(f"PASS {len(found)} natural bays that one straight wall closes, with {min(b['volume'] for b in found)} to {max(b['volume'] for b in found)} blocks of water", flush=True)

        # For pictures of the same coast in the game of a player.
        if not known:
            (HOME / "bays.json").write_text(json.dumps([{**{k: b[k] for k in ("along", "side", "wall", "gate", "volume")}, "top": top, "deep": [[*w, d] for w, d in b["deep"].items()], "water": sorted(b["water"])} for b in found]), "utf-8")

        spot = lambda *p: ",".join(map(str, p))  # noqa: E731
        pond = lambda b: s.host("pond " + spot(b["gate"][0], top, b["gate"][1]))  # noqa: E731
        slow, named, search = [], 0, []
        for n, b in enumerate(found):
            gx, gz = b["gate"]
            s.host(f"move {FOUNDER} {spot(gx, top + 3, gz)}", 60)
            for w in sorted(b["wall"], key=lambda w: w == b["gate"]):  # The gate comes last, or it looks at a wall that is not finished.
                low = top - b["deep"][w] + 1
                if w == b["gate"]:
                    if low < top:
                        s.host(f"set kinandcraft:kuapa-loose-whole-granite {spot(w[0], low, w[1])} {spot(w[0], top - 1, w[1])}")
                    s.host(f"set kinandcraft:makaha-standard-clear-{'north' if b['along'] else 'east'} {spot(w[0], top, w[1])} {spot(w[0], top, w[1])}")
                else:
                    s.host(f"set kinandcraft:kuapa-loose-whole-granite {spot(w[0], low, w[1])} {spot(w[0], top, w[1])}")
            know = wait(lambda: (k := pond(b))["Problem"] != "new" and k, 40, "the gate to look at its water", .5)
            print(f"  Bay {n + 1} at {gx},{gz}: wall of {len(b['wall'])}, {b['volume']} blocks, deepest {b['deepest']}. The gate says '{know['Problem']}' {know['Where'][:3]}, {know['Volume']} blocks, deepest {know['Deepest']}, leak {know['Seep']:.1f}, {know['Took']:.1f} ms", flush=True)
            b["right"] = know["Problem"] == "" and abs(know["Volume"] - b["volume"]) <= max(4, b["volume"] * .1)
            slow.append(know["Took"])
            assert sum(not o.get("right", True) for o in found) < 3, "Three of them are wrong already"
            if not b["right"]:
                continue
            # One block of the wall is missing.
            gap = next(w for w in sorted(b["wall"], key=lambda w: -b["deep"][w]) if w != b["gate"])
            hole = spot(gap[0], top - b["deep"][gap] // 2, gap[1])
            s.host(f"set air {hole} {hole}")
            s.host(f"set saltwater-still-7 {hole} {hole}")
            s.host(f"notice {hole}")
            know = wait(lambda: (k := pond(b))["Problem"] != "" and k, 75, "the gate to notice the hole", .5)
            named += know["Problem"] == "open" and know["Where"] == [hole]
            print(f"    A hole at {hole}: '{know['Problem']}' {know['Where']}, {know['Took']:.1f} ms", flush=True)
            search.append(know["Took"])
            s.host(f"set kinandcraft:kuapa-loose-whole-granite {hole} {hole}")
            s.host(f"notice {hole}")
            wait(lambda: pond(b)["Problem"] == "", 75, "the gate to know that it is closed again", .5)
        right = [b for b in found if b["right"]]
        assert len(right) >= .9 * len(found), f"Only {len(right)} of {len(found)} ponds are recognised"
        assert named == len(right), f"{named} of {len(right)} holes named"
        # Both run beside the game. The search for a hole takes longer, and nobody waits for it, so it may take a second when the computer has other work.
        assert max(slow) < 100 and max(search) < 1000, (slow, search)
        print(f"PASS {len(right)} of {len(found)} are recognised, {named} of {named} holes are named exactly, a look takes {max(slow):.0f} ms at most, and the search for a hole {max(search):.0f} ms, both beside the game", flush=True)
        s.healthy()

        # Weeks go by.
        b = max(right, key=lambda b: b["volume"])
        gx, gz = b["gate"]
        gate = spot(gx, top, gz)
        s.host(f"move {FOUNDER} {spot(gx, top + 3, gz)}", 60)
        assert pond(b)["Count"] < 8, pond(b)

        def nine_days(days):
            """Somebody comes by once in a while and clears the gate. In the frost they have to break the ice first."""
            s.do("time add 9 days", "")
            know = wait(lambda: (k := pond(b))["Behind"] < 1 and k, 30, "the pond to catch up", .2)
            print(f"  Day {days}: {know['Count']:.0f} fish, {know['Grown']:.0f} of them grown, {know['Weight']:.1f} kg, oxygen {know['Oxygen']:.2f}, algae {know['Algae']:.1f}, weed {know['Clog']:.2f}, {know['Warmth']:.0f} degrees {know['Troubles']} ({know['Block']})", flush=True)
            for _ in range(1 + ("iced" in know["Block"])):
                s.host(f"press {FOUNDER} {gate} 1.7")
                time.sleep(2)
            return know

        for week in range(5):
            know = nine_days(9 * (week + 1))
        assert know["Count"] >= 5 and know["Grown"] >= 2, know
        assert pond(b)["Clog"] < .1, pond(b)
        print(f"PASS after 45 days {know['Count']:.0f} fish are in it, and {know['Grown']:.0f} are grown. By hand the gate gets clear", flush=True)

        # With a net.
        s.host(f"mode {FOUNDER} Survival")
        s.host(f"hold {FOUNDER} kinandcraft:dipnet 1")
        for _ in range(14):
            if pond(b)["Gather"]:
                break
            s.do("time add 1 hour", "")
        assert pond(b)["Gather"]
        before = pond(b)
        for _ in range(8):
            s.host(f"press {FOUNDER} {gate} 1.4")
            time.sleep(1.7)
        bag, now, net = s.host(f"bag {FOUNDER}"), pond(b), s.host(f"hold {FOUNDER}")
        fish = {k: n for k, n in bag.items() if k.startswith("fishraw-saltwater-")}
        print(f"  Eight tries with the net: {fish}. Before that {before['Count']:.1f} fish, now {now['Count']:.1f}. The net: {net}", flush=True)
        # While they fish others may come in with the tide.
        assert 1 <= sum(fish.values()) < 8 and -.6 < sum(fish.values()) - (before["Count"] - now["Count"]) < 2, (fish, before["Count"], now["Count"])
        assert net["Left"] == 120 - 8, net
        print(f"PASS a player catches {sum(fish.values())} fish in eight tries, and they are missing in the pond", flush=True)

        # What one can see. (#702)
        s.host(f"mode {FOUNDER} Creative")
        side = next(w for w in b["wall"] if w != b["gate"])
        s.host(f"move {FOUNDER} {spot(side[0], top + 1, side[1])}", 60)
        there = lambda: s.host(f"pondfish {gx},{gz} 60")  # noqa: E731
        most = min(12, int(pond(b)["Grown"]))
        fish = wait(lambda: (f := there()) and len(f) >= most and f, 90, f"{most} fish to be seen", 1)
        seen = 0
        for _ in range(20):
            fish = there()
            seen = max(seen, len(fish))
            out = [f for f in fish if f["Alive"] and not any((int(f["X"]) + i, int(f["Z"]) + j) in b["water"] or (int(f["X"]) + i, int(f["Z"]) + j) == b["gate"] for i in (-1, 0, 1) for j in (-1, 0, 1))]
            assert not out, out
            assert len(fish) <= 12, len(fish)
            time.sleep(1)
        before = pond(b)["Count"]
        s.host(f"hurt {fish[0]['Id']} 50")
        wait(lambda: before - 1.4 < pond(b)["Count"] < before - .6, 15, "the killed one to be missing", .5)
        weed = s.host(f"cells {min(c[0] for c in b['water'])},{top - 8},{min(c[1] for c in b['water'])} {max(c[0] for c in b['water'])},{top},{max(c[1] for c in b['water'])} pondalgae")
        assert weed and all(tuple(map(int, p.split(",")))[::2] in b["water"] for p in weed), weed
        print(f"PASS up to {seen} fish are to be seen, all inside the wall. A killed one is missing in the count. Algae grow at {len(weed)} places of the floor", flush=True)
        s.host(f"move {FOUNDER} {spot(gx + 90, top + 30, gz)}", 60)
        wait(lambda: not there(), 20, "the fish to be put away", 1)
        s.host(f"move {FOUNDER} {spot(side[0], top + 1, side[1])}", 60)
        print("PASS when nobody is near there are none", flush=True)

        # Storms. (#701)
        box = f"{min(w[0] for w in b['wall']) - 4},{top - 8},{min(w[1] for w in b['wall']) - 4} {max(w[0] for w in b['wall']) + 4},{top + 3},{max(w[1] for w in b['wall']) + 4}"
        around = lambda: {p: c for p, c in s.host(f"cells {box}").items() if "water" not in c and "algae" not in c and "seaweed" not in c}  # noqa: E731
        whole, count, hours, cracked = around(), pond(b)["Count"], 0, None
        while hours < 60:
            hours += 1
            did = s.host(f"gale {gate} 1 0 .5")
            if did == "cracked" and not cracked:
                cracked = next(p for p, c in around().items() if "kuapa-loose-cracked" in c)
                s.host(f"hold {FOUNDER} game:stone-granite 8")
                s.host(f"mode {FOUNDER} Survival")
                s.host(f"press {FOUNDER} {cracked} .1")
                time.sleep(.5)
                assert "whole" in around()[cracked] and s.host(f"hold {FOUNDER}")["Count"] == 6, (around()[cracked], s.host(f"hold {FOUNDER}"))
                s.host(f"mode {FOUNDER} Creative")
            if did == "broken":
                break
        now = around()
        lost = {p for p in whole if p not in now}
        others = {p for p in whole if p in now and now[p] != whole[p] and "kuapa" not in whole[p]}
        know = wait(lambda: (k := pond(b))["Problem"] == "open" and k, 75, "the gate to know of the hole", .5)
        assert did == "broken" and len(lost) == 1 and not others and know["Where"] == list(lost), (did, lost, others, know["Where"])
        assert count * .5 < know["Count"] < count, (count, know["Count"])
        print(f"PASS a storm cracks the wall first, two stones mend a crack. After {hours} blows one block is gone at {know['Where'][0]}, and {count - know['Count']:.0f} of {count:.0f} fish with it. Nothing else is touched", flush=True)
        for p, c in whole.items():
            if "kuapa" in c and now.get(p) != c:
                s.host(f"set {c if ':' in c else 'kinandcraft:' + c} {p} {p}")
        s.host(f"notice {gate}")
        wait(lambda: pond(b)["Problem"] == "", 75, "the pond to be closed again", .5)

        # Power cut.
        s.do("autosavenow", "")
        time.sleep(4)
        before = pond(b)
        s.kill()
        s.start()
        s.join(FOUNDER, (gx, top + 3, gz), "admin")
        s.host(f"mode {FOUNDER} Creative")
        now = wait(lambda: (k := pond(b)) != "nothing" and k["Volume"] and k, 60, "the gate to know its pond again", .5)
        assert abs(now["Count"] - before["Count"]) < 1 and now["Problem"] == "" and now["Block"] == before["Block"], (before, now)
        wait(lambda: len(there()) <= 12 and all(f["Alive"] for f in there()), 20, "the fish from before to be gone", 1)
        print(f"PASS after a power cut it is the same pond with {now['Count']:.0f} fish", flush=True)

        # Another gate for the same pond.
        where = lambda w: (w[0] - gx, w[1] - gz)  # noqa: E731
        other = next((w for w in b["wall"] if max(map(abs, where(w))) >= 2 and (w[0] + (0 if b["along"] else b["side"]), w[1] + (b["side"] if b["along"] else 0)) in b["water"]), None)
        if other:
            second = spot(other[0], top, other[1])
            s.host(f"set air {second} {second}")
            s.host(f"set saltwater-still-7 {second} {second}")
            s.host(f"set kinandcraft:makaha-wide-clear-{'north' if b['along'] else 'east'} {second} {second}")
            s.host(f"notice {second}")
            two = wait(lambda: (k := s.host("pond " + second))["Chief"] and k, 75, "the second gate to join the pond", .5)
            assert two["Chief"] == gate and abs(two["Count"] - now["Count"]) < 2, (two, now)
            s.host(f"set kinandcraft:kuapa-loose-whole-granite {second} {second}")
            print("PASS a second gate belongs to the same pond, with the same fish", flush=True)
        else:
            print("  This pond has no room for a second gate", flush=True)

        # Three more weeks, and it is winter.
        before = pond(b)["Count"]
        for week in range(5, 8):
            know = nine_days(9 * (week + 1))
        assert "iced" in know["Block"] and "ice" in know["Troubles"] and know["Count"] > before * .6, (before, know)
        now = pond(b)
        assert "iced" not in now["Block"] and now["Clog"] < .05, now
        print(f"PASS in December there is ice in the gate, and {know['Count']:.0f} of {before:.0f} fish are still there. First the ice breaks, and then the gate gets clear", flush=True)

        # Back to the sea.
        s.host(f"notice {gate}")
        wait(lambda: pond(b)["Problem"] == "", 75, "the pond to be closed", .5)
        gap = next(w for w in b["wall"] if w != b["gate"] and (w[0] + (0 if b["along"] else b["side"]), w[1] + (b["side"] if b["along"] else 0)) in b["water"])
        s.host(f"set air {spot(gap[0], top, gap[1])} {spot(gap[0], top, gap[1])}")
        s.host(f"set saltwater-still-7 {spot(gap[0], top, gap[1])} {spot(gap[0], top, gap[1])}")
        s.host(f"notice {gate}")
        wait(lambda: pond(b)["Problem"] == "open", 75, "the gate to notice", .5)
        before = pond(b)["Count"]
        s.do("time add 24 hours", "")
        now = wait(lambda: (k := pond(b))["Behind"] < 1 and k, 30, "a day to go by", .5)
        assert now["Count"] < before * .3, (before, now["Count"])
        print(f"PASS through a hole the fish leave: of {before:.0f} there are {now['Count']:.0f} after a day", flush=True)
        s.healthy()
        wrong = re.findall(r".*(?:Failed resolving|could not be found|Missing mapping).*kinandcraft.*(?:kuapa|makaha|fishpond|dipnet).*", s.text())
        assert not wrong, wrong[:5]
        assert not there() or len(there()) <= 12, there()
        print("PASS the fishpond works on a natural coast", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), int(sys.argv[2]) if len(sys.argv) > 2 else 4711, *sys.argv[3:])

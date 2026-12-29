"""#608: people press cobblestone of stones and clay, and what they build next stands on it.

    python -B tests/live/footing.py <engine folder> <saved world> [bare|high]

Everybody has a roof already. Where the land has too few stones or too little clay, some more of both are laid into it, far from the houses, and nobody gets any cobblestone. The next building
has its lowest row of the rock of the land. With "bare" there is no clay: they build with wood, and nobody waits for stones.
With "high" the only clay lies on top of rocks that nobody can climb. They mean to build with stone, find out that they do not get to it, and finish the building with wood.
"""
from collections import Counter
from pathlib import Path
import sys

from server import ROOT, wait
from works import Site

HOME, PORT = ROOT / "run/footing", 48074


def main(engine, saved, way=""):
    bare, high = way == "bare", way == "high"
    c = Site(engine, saved, HOME, PORT + {"": 0, "bare": 4, "high": 12}[way], True)
    s = c.s
    try:
        c.begin()
        x, y, z = c.x, c.y, c.z
        near_ = f"{x - 40},{y - 8},{z - 40} {x + 40},{y + 9},{z + 40}"
        wide = f"{x - 64},{y - 24},{z - 64} {x + 64},{y + 40},{z + 64}"

        def lies():
            """Stones and clay around the village: a boulder has several."""
            all_ = Counter()
            for code in s.host(f"cells {near_} (loosestones|looseboulders|rawclay)-").values():
                what, kind = code.split("-")[:2]
                all_[("clay-" if what == "rawclay" else "stone-") + kind] += 4 if what == "looseboulders" else 1
            return all_
        chests = s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-")
        held = lambda code: sum(n for chest in chests for k, n in s.host(f"chest {chest}").items() if k.startswith(code))
        there = lies()
        print(f"  around the village: {dict(there)}. In the chests: {held('stone-')} stones, {held('clay-')} clay, {held('cobblestone-')} cobblestone", flush=True)
        if bare or high:
            for at in [a for a, code in s.host(f"cells {near_} rawclay-").items()]:
                s.host(f"set soil-low-none {at} {at}")
            for chest in chests:
                for kind in ("blue", "red", "fire"):
                    s.host(f"take {chest} clay-{kind}")
            assert not any(k.startswith("clay-") for k in lies()) and not held("clay-"), "There is still clay"
        if not bare:
            rock = max((k for k in there if k.startswith("stone-")), key=there.get, default="stone-granite").split("-")[1]
            boulders, clay = max(0, 200 - there[f"stone-{rock}"]) // 4 + 1, 0 if high else max(0, 24 - max(there[f"clay-{k}"] for k in ("blue", "red", "fire")))
            laid = Counter()
            for a, b in ((30, 20), (-30, 20), (20, -30), (-20, -30), (30, -20), (-30, -20), (20, 30), (-20, 30)):
                for column, (dx, dz) in zip(sum(s.host(f"tops {x + a},{z + b} 4"), []), ((i, j) for j in range(-4, 5) for i in range(-4, 5))):
                    high, *codes = column.split(" ")
                    soil = next((n for n, code in enumerate(codes) if code.startswith("soil-")), None)
                    if soil is None or soil > 1 or codes[0].startswith(("water", "log", "leaves")) or (dx + dz) % 2:
                        continue
                    ground = int(high) - soil
                    if laid["clay"] < clay:
                        s.host(f"set rawclay-blue-none {x + a + dx},{ground},{z + b + dz} {x + a + dx},{ground},{z + b + dz}")
                        s.host(f"set air {x + a + dx},{ground + 1},{z + b + dz} {x + a + dx},{ground + 1},{z + b + dz}")
                        laid["clay"] += 1
                    elif laid["boulders"] < boulders:
                        s.host(f"set looseboulders-{rock}-free {x + a + dx},{ground + 1},{z + b + dz} {x + a + dx},{ground + 1},{z + b + dz}")
                        laid["boulders"] += 1
            if high:
                rocks = 0
                for a, b in ((34, 0), (-34, 0), (0, 34), (0, -34), (28, 28), (-28, -28)):
                    top = max(int(t.split(" ")[0]) for t in sum(s.host(f"tops {x + a},{z + b} 3"), []))
                    if top + 4 - y > 8 or rocks == 3:
                        continue
                    s.host(f"set rock-{rock} {x + a - 3},{top - 3},{z + b - 3} {x + a + 3},{top + 3},{z + b + 3}")
                    s.host(f"set rawclay-blue-none {x + a - 3},{top + 4},{z + b - 3} {x + a + 3},{top + 4},{z + b + 3}")
                    s.host(f"set air {x + a - 3},{top + 5},{z + b - 3} {x + a + 3},{top + 7},{z + b + 3}")
                    rocks += 1
                assert rocks, "There is no place for a rock."
                print(f"  {rocks} rocks with clay on top stand there, four blocks high", flush=True)
            print(f"  laid into the land: {dict(laid)}. Now around the village: {dict(lies())}", flush=True)
        blocks = lambda: Counter(s.host(f"cells {wide} cobblestone-").values())
        before, had = blocks(), held("cobblestone-")
        seen, stone, done = {}, {}, []

        def look():
            now = {w["Id"]: w for w in c.works()}
            for w in now.values():
                of = {k: v for k, v in w["Used"].items() if v.startswith("cobblestone-")}
                if w["Id"] not in seen or seen[w["Id"]] != of:
                    print(f"  {c.since():>5} s  the {w['Plan']} is of {w['Used']}, and {w['Left']} parts are missing", flush=True)
                seen[w["Id"]] = of
                if of:
                    stone[w["Id"]] = w["Plan"]
            done.extend(i for i in seen if i not in now and i not in done)
            c.look()
            return now
        if bare:
            wait(lambda: (look(), done)[1], 3600, "something to be done without clay", 2)
            assert not stone, stone
            print(f"PASS after {c.since()} s without clay they build with wood, and nobody waits", flush=True)
        else:
            wait(lambda: (look(), stone)[1], 1800, "a building that is meant to stand on stone", 1)
            print(f"PASS after {c.since()} s they want a footing of stone: {seen}", flush=True)
            if high:
                wait(lambda: (look(), any(not seen[i] for i in stone))[1], 1800, "them to give up the stone", 1)
                print(f"PASS after {c.since()} s they do not count on the clay any more", flush=True)
            wait(lambda: (look(), [i for i in stone if i in done])[1], 3600, "it to be done", 2)
            if high:
                assert not held("clay-"), "Somebody got up there"
                print(f"PASS after {c.since()} s the {', '.join(stone.values())} is done, without stone", flush=True)
                return
            now = blocks()
            new = sum(now.values()) - sum(before.values())
            assert new > had + 4 and all(seen[i] for i in stone), (new, had, seen)
            print(f"PASS after {c.since()} s the {', '.join(stone.values())} stands on {new} blocks of cobblestone, and only {had} lay there before: {dict(now - before)}", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4) or sys.argv[3:] not in ([], ["bare"], ["high"]):
        sys.exit("Give the folder that holds SocietySim.Cli.dll, and the saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *sys.argv[3:])

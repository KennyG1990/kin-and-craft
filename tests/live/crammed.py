"""Live trial: the chest of a house is full of what that house does not take, and what it lacks lies in another one (#513).

    python -B tests/live/crammed.py <folder with SocietySim.Cli.dll> <saved world> [wood | all]

In the saved world everybody walks to and fro with ten logs of maple. The house lacks a ridge of birch, earth and a floor. Its chest is
full of dry grass, and the boards and the earth lie in the chest next to it. Nobody helps them. They make room, bring what is there,
and the house gets done.

With "wood" nobody has any birch left, and plenty of maple lies there instead. The ridge has to be of birch like the roof, so the wood
cutter goes for a birch although their store is full enough (#604).

With "all" a player has filled every free place in every chest with flax. Nobody can put anything down any more, also not what they carry. They
make another chest and go on, and none of the flax gets lost.
"""
from collections import Counter
import re
import shutil
import sys
import time
from pathlib import Path

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/crammed", 48058


def main(engine, saved, wood=False, everything=False):
    s = Wild(engine, HOME.with_name("crammed-wood" if wood else "crammed-all") if wood or everything else HOME, PORT + 4 * wood + 8 * everything)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began, told, full = time.monotonic(), {}, []
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        s.do("time set 8", "time set")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        boxes = lambda: s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-")
        chests = boxes()

        def goods():
            """All that lies in their chests or is in their packs, and where the grass lies."""
            chests = boxes()
            for _ in range(30):  # Nobody moves anything between a chest and a pack while it counts, or that would be there twice.
                packs = [p["Pack"] or {} for p in near(s, at)]
                lies = {c: Counter(s.host(f"chest {c}")) for c in chests}
                if packs == [p["Pack"] or {} for p in near(s, at)]:
                    break
            has = sum(lies.values(), Counter()) + sum(map(Counter, packs), Counter())
            # What they made of it is not lost: four stones for each place of a path (#629), and a flint for an axe (#640).
            paved = len(s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} stonepath"))
            return has + Counter({"stone-granite": 4 * paved, "flint": has["axe-flint"] + has["axehead-flint"]}), lies
        if wood:
            for c in chests:
                has = s.host(f"chest {c}")
                for start in ("plank-birch", "planks-birch", "log-placed-birch"):
                    if any(code.startswith(start) for code in has):
                        s.host(f"take {c} {start}")
                if has.get("log-placed-maple-ud"):
                    s.host(f"stuff {c} 2 log-placed-maple-ud:32")
            # They have felled all that grew around. One birch stands there again, about 30 blocks away.
            planted = None
            for a, b in ((30, 0), (-30, 0), (0, 30), (0, -30), (24, 24), (-24, 24), (24, -24), (-24, -24)):
                level = set()
                for column in sum(s.host(f"tops {x + a},{z + b} 2"), []):
                    high, *codes = column.split(" ")
                    soil = next((n for n, code in enumerate(codes) if code.startswith("soil-")), None)
                    level.add(int(high) - soil if soil is not None and all(code.startswith(("tallgrass", "flower", "air")) for code in codes[:soil]) else None)
                ground = level.pop() if len(level) == 1 else None
                if ground:
                    s.host(f"set leaves-grown1-birch {x + a - 1},{ground + 7},{z + b - 1} {x + a + 1},{ground + 9},{z + b + 1}")
                    s.host(f"set log-grown-birch-ud {x + a},{ground + 1},{z + b} {x + a},{ground + 8},{z + b}")  # Eight logs are enough for the whole ridge.
                    planted = (x + a, ground + 1, z + b)
                    break
            assert planted, "There is no level ground for a tree."
            print("A birch stands at {},{},{}".format(*planted), flush=True)
        if everything:
            for c in chests:
                assert s.host(f"stuff {c} 0 flaxfibers:16") == 0, c
        before, lies = goods()
        house = max(lies, key=lambda c: lies[c]["slantedroofing-birch-east-free"])
        # With "all" they are at work already while the chests get full, so that some of the grass can be on its way.
        assert (everything or (wood or lies[house]["drygrass"] > 200) and not lies[house]["plank-birch"]) and (before["log-placed-maple-ud"] >= 48 and not before["plank-birch"] if wood else before["plank-birch"] > 200), lies
        beds = lambda: sum(1 for v in s.host("homes") for home in v["Beds"].values() if home)
        had = beds()
        print(f"The chest of the house is {house}: {dict(lies[house])}", flush=True)

        def look():
            for p in near(s, at):
                what = p["Now"]["activity"]
                if told.get(p["Name"]) != what:
                    told[p["Name"]] = what
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {what[:150]} {p['Pack'] or ''}", flush=True)
                    if "is full" in what:
                        full.append((round(time.monotonic() - began), p["Name"], what))
            s.healthy()
            return s.host(f"chest {house}")

        if everything:
            wait(lambda: look() and len(boxes()) > len(chests), 900, "somebody to put up another chest", 2)
            new, = set(boxes()) - set(chests)
            print(f"PASS after {time.monotonic() - began:.0f} s another chest stands at {new}", flush=True)
            wait(lambda: look() and s.host(f"chest {new}"), 300, "the first things to lie in it", 2)

        def roomy():
            has = look()
            # A stack of it may stay once there is room again.
            return has.get("drygrass", 0) <= 64 and "slantedroofingridge-thatch-ns-free" not in has
        wait(roomy, 400, "the grass to go out of that chest", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s {lies[house]['drygrass'] - s.host(f'chest {house}').get('drygrass', 0)} grass and the ridges of thatch are out of the chest of the house", flush=True)
        if wood:
            def birch():
                look()
                return goods()[0]["log-placed-birch-ud"]
            wait(birch, 1800, "somebody to bring birch", 2)
            print(f"PASS after {time.monotonic() - began:.0f} s there is birch again: {goods()[0]['log-placed-birch-ud']} logs, and {goods()[0]['log-placed-maple-ud']} of maple lay there all the time", flush=True)
        maple = 0

        def done():
            nonlocal maple
            maple = max(maple, look().get("log-placed-maple-ud", 0))
            return beds() > had
        wait(done, 2400, "the house to be done", 2)
        now, _ = goods()
        lost = {c: (before[c], now[c]) for c in ("stone-granite", "stone-peridotite", "flint", "slantedroofingridge-thatch-ns-free", "seeds-cabbage", "seeds-carrot", "flaxfibers") if now[c] < before[c]}
        assert not lost and now["drygrass"] > before["drygrass"] - 24, (lost, before["drygrass"], now["drygrass"])
        # With every chest full the maple logs for the wall also lie there for a while. Then the house itself shows that none of it is of maple.
        assert (len(full) <= 3 or everything) and (maple <= 2 or wood or everything), (maple, full)
        # #871. The tool chest was full, too, so that the axe may lie anywhere. The wood cutter has to find it.
        lacks = [p["Now"].get("lacking") or "" for p in near(s, at)]
        assert not any("no other tool chest" in t for t in lacks), lacks
        if wood or everything:
            ridges = s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} slantedroofingridge-maple")
            assert not ridges, ridges
        print(f"PASS after {time.monotonic() - began:.0f} s the house is done, out of boards that lay there: {before['plank-birch']} before, {now['plank-birch']} now. "
              f"Nothing is lost, nobody brought maple for a roof of birch, and somebody stood at a full chest {len(full)} times", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        sys.exit("Give the folder that holds SocietySim.Cli.dll, and the saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], sys.argv[3:] == ["wood"], sys.argv[3:] == ["all"])

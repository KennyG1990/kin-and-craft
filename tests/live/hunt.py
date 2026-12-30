"""Live trial: a camp with nothing to eat makes a spear, goes hunting, and roasts the meat over its fire (#203, #477).

    python -B tests/live/hunt.py <folder with SocietySim.Cli.dll> <saved world> [roast | two]

The saved world is that of a camp with a house. All food and every spear is taken out of its chests, no berries are ripe, and four deer
and three hares walk about outside. Nobody gets an order. The server ends while the meat is over the fire, and nothing gets lost. The
last two deer stay alive, and with enough food nobody goes hunting any more. Whoever is hurt while hunting comes home. With "roast" the
meat is there from the beginning, nobody lights the fire while it rains or hunts while the meat is on its way there, and in the evening
they eat it. A visitor has a chest with bread and boards next to the camp, and nobody uses it (#480).
With "two" only a builder and an arborist are left of the camp, and one of them brings home game (#837).
"""
import math
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/hunt", 47972
MEAT = re.compile(r"(?:game:)?(redmeat|bushmeat|poultry)-(raw|cooked)")


def main(engine, saved, roast=False, two=False):
    s = Wild(engine, HOME.with_name("hunt" + "-roast" * roast + "-two" * two), PORT + 2 * roast)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began = time.monotonic()

    def begin():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        return at
    told = {}

    def look():
        """What everybody does, told once for each change."""
        now = {p["Name"]: (p["Now"]["activity"] or "", p["Pack"] or {}) for p in near(s, at, 120)}
        for n, (a, pack) in now.items():
            if told.get(n) != a and re.search("spear|Hunt|Cutting up|Roast|meat|Coming home|got away|firewood|fire|is full|could not", a):
                print(f"  {time.monotonic() - began:5.0f} s  {n}: {a} {pack or ''}", flush=True)
            told[n] = a
        s.healthy()
        return {n: a for n, (a, _) in now.items()}
    try:
        at = begin()
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        if two:
            for p in near(s, at, 120):
                if p["Now"]["trade"] not in ("Builder", "Arborist", "Wood cutter"):
                    s.host(f"gone {p['Id']}")
            left_ = wait(lambda: len(q := near(s, at, 120)) == 2 and q, 30, "the others to be gone")
            print("Only two are left:", [(p["Name"], p["Now"]["trade"]) for p in left_], flush=True)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        chests = s.host(f"find {area} chest-")
        for c in chests:
            for kind in ("fruit-", "mushroom-", "bread-", "spear", "redmeat", "bushmeat", "poultry"):
                s.host(f"take {c} {kind}")
        s.host(f"ripen {area} no")
        if two:  # As long as something grows there they pick that first.
            gone = sum(s.host(f"barren {x - 128 + 64 * i},{y - 30},{z - 128 + 64 * j} {x - 65 + 64 * i},{y + 40},{z - 65 + 64 * j}") for i in range(4) for j in range(4))
            print(f"{gone} plants with something to eat are gone.", flush=True)
        lies = {c: s.host(f"chest {c}") for c in chests}
        finds = max(lies, key=lambda c: sum(n for k, n in lies[c].items() if k.startswith(("stone-", "flint"))))
        print("Their chests:", lies, flush=True)
        for kind in ("drygrass", "soil-"):
            s.host(f"take {finds} {kind}")
        s.host(f"fill {finds} flint:6 stick:16")
        # The free ground around the camp, some way off.
        ground = {}
        for part in ((x - 34, x - 20), (x + 20, x + 34)):
            for k, v in s.host(f"cells {part[0]},{y - 8},{z - 20} {part[1]},{y + 8},{z + 20}").items():
                cx, cy, cz = map(int, k.split(","))
                if not v.startswith(("tallgrass", "flower", "loose", "fern", "leaves", "fallen")) and cy > ground.get((cx, cz), (-999, ""))[0]:
                    ground[cx, cz] = (cy, v)
        spots = [(cx, h + 1, cz) for (cx, cz), (h, v) in sorted(ground.items()) if v.startswith("soil-")]
        assert len(spots) >= 40, len(spots)
        spots = spots[::len(spots) // 7][:7]
        for code, spot in zip(("deer-fallow-adult-male", "deer-fallow-adult-female") * 2 + ("hare-european-adult-male", "hare-european-adult-female", "hare-european-adult-male"), spots):
            s.host(f"spawn {code} {','.join(map(str, spot))}")
        # A visitor's chest, on open ground beside the camp.
        near_by = {}
        for k, v in s.host(f"cells {x - 19},{y - 6},{z - 19} {x + 19},{y + 6},{z + 19}").items():
            cx, cy, cz = map(int, k.split(","))
            if not v.startswith(("tallgrass", "flower", "loose", "fern")) and cy > near_by.get((cx, cz), (-999, ""))[0]:
                near_by[cx, cz] = (cy, v)
        open_ground = [(cx, h + 1, cz) for (cx, cz), (h, v) in sorted(near_by.items()) if 13 <= max(abs(cx - x), abs(cz - z)) <= 17
                       and all(near_by.get((cx + i, cz + j), (0, ""))[1].startswith("soil-") for i in range(-2, 3) for j in range(-2, 3))]
        assert open_ground, "There is no open ground beside the camp."
        visitor = ",".join(map(str, open_ground[len(open_ground) // 2]))
        s.host(f"set chest-east {visitor} {visitor}")
        s.host(f"fill {visitor} bread-spelt-perfect:20 plank-birch:12 firewood:8 spear-generic-copper:1")
        theirs = s.host(f"chest {visitor}")
        assert len(theirs) == 4, theirs
        print("A visitor has a chest at", visitor, theirs, flush=True)
        herd = lambda: [e["Code"] for e in s.host(f"herd {x},{z} 110")]  # noqa: E731
        time.sleep(2)
        print("Animals around:", sorted(herd()), flush=True)
        s.host("fed 60")
        fire = min((c for c in s.host(f"find {area} firepit-")), key=lambda c: math.dist(tuple(map(int, c.split(","))), (x, y, z)))

        def meat():
            """Raw and roasted, in chests, over the fire and on people."""
            n = {"raw": 0, "cooked": 0}
            for goods in [s.host(f"chests {area}")] + [p["Pack"] or {} for p in near(s, at, 120)]:
                for code, count in goods.items():
                    if m := MEAT.match(code):
                        n[m[2]] += count
            return n
        if roast:
            # A fire under a roof burns in the rain, too, and they know that. So only those under the open sky stay.
            for pit in s.host(f"find {area} firepit-"):
                px, py, pz = map(int, pit.split(","))
                if s.host(f"cells {px},{py + 1},{pz} {px},{py + 14},{pz}"):
                    s.host(f"set air {pit} {pit}")
                    print("A fire under a roof is gone:", pit, flush=True)
            open_fires = s.host(f"find {area} firepit-")
            assert fire in open_fires, (fire, open_fires)
            s.host("rain 1")
            s.host(f"take {finds} stone-")  # By now it can be full.
            s.host(f"fill {finds} redmeat-raw:11 spear-generic-flint:1")
            end = time.monotonic() + 120
            while time.monotonic() < end:
                assert not any("lit" in what for what in s.host(f"cells {area.split()[0]} {area.split()[1]} firepit-").values()), "Somebody lit a fire in the rain."
                assert not any(a.startswith("Roast") for a in look().values()), ("Somebody roasts in the rain.", told)
                time.sleep(1)
            s.host("rain 0")
            print("PASS for two minutes of rain nobody lit the fire", flush=True)
        else:
            done = []

            def hunts():
                doing = look()
                if two and doing != (done[-1] if done else None):
                    done.append(doing)
                    print(f"  {time.monotonic() - began:5.0f} s  {doing}", flush=True)
                return any(a.startswith("Hunting") for a in doing.values())
            wait(hunts, 1500 if two else 900, "somebody to go hunting", 1)
            print(f"PASS after {time.monotonic() - began:.0f} s somebody goes hunting, with a spear that they made", flush=True)
            # Hurt on the way, they come home and do not go again before they are well.
            who = next(q for q in near(s, at, 120) if (q["Now"]["activity"] or "").startswith("Hunting"))
            s.host(f"hurt {who['Id']} 14")
            began_home = time.monotonic()

            def home():
                q = next((q for q in near(s, at, 120) if q["Id"] == who["Id"]), None)
                assert q, f"{who['Name']} is gone."
                look()
                return not (q["Now"]["activity"] or "").startswith(("Hunting", "Cutting up")) and math.hypot(q["X"] - x, q["Z"] - z) < 24
            wait(home, 120, "the hurt hunter to come home", .5)
            end = time.monotonic() + 45
            while time.monotonic() < end:
                assert not told[who["Name"]].startswith("Hunting"), "They went again although they are hurt."
                look()
                time.sleep(1)
            print(f"PASS {who['Name']} was hurt while hunting, was home after {end - 45 - began_home:.0f} s, and stayed", flush=True)
            s.host("heal")
        wait(lambda: look() and meat()["raw"] + meat()["cooked"] > 0, 900, "meat", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s there is meat: {meat()}", flush=True)
        if two:
            wait(lambda: look() is not None and any(MEAT.match(k) for k in s.host(f"chests {area}")), 600, "the meat to be in a chest or over the fire", 1)
            s.healthy()
            print(f"PASS after {time.monotonic() - began:.0f} s a builder and an arborist by themselves have brought home game", flush=True)
            return
        wait(lambda: look() is not None and "lit" in s.host(f"cells {fire} {fire}").get(fire, ""), 900, "the meat to be over the fire", 1)
        time.sleep(8)
        look()
        before, over = meat(), s.host(f"chest {fire}")
        print("Over the fire:", over, "and in all:", before, flush=True)
        s.stop()
        at = begin()
        after = meat()
        assert sum(after.values()) >= sum(before.values()), ("Meat is gone.", before, after)
        print(f"PASS the server ended while it was over the fire, and no meat is gone: {before} before, {after} after", flush=True)
        wait(lambda: look() and meat()["cooked"] >= min(6, sum(after.values())), 900, "all of it to be done", 2)
        wait(lambda: sum(n for k, n in s.host(f"chests {area}").items() if "-cooked" in k) > 0 and look() or None, 300, "it to be in the chest", 2)
        print(f"PASS after {time.monotonic() - began:.0f} s it is roasted: {meat()}. In the chests: { {k: n for k, n in s.host(f'chests {area}').items() if re.search('meat|poultry|hide|fat|bone|spear', k)} }", flush=True)
        if not roast:
            hides = {k: n for goods in [s.host(f"chests {area}")] + [q["Pack"] or {} for q in near(s, at, 120)] for k, n in goods.items() if "hide-raw" in k}
            assert hides, "They left the hide of the deer behind."
            print("PASS and they brought home", hides, flush=True)
        if roast:
            assert sum(meat().values()) == 11, ("Somebody went hunting while there was enough meat.", meat())
            print("PASS nobody went hunting while enough meat was on its way", flush=True)
            # In the evening they eat it.
            s.host("fed 40")
            had = meat()["cooked"]
            s.do("time set 17", "time set")
            wait(lambda: any(a.startswith("Eating") and "meat" in a.lower() for a in look().values()), 500, "somebody to eat of it", .5)
            wait(lambda: look() and not any(a.startswith("Eating") for a in look().values()) and meat()["cooked"] < had, 300, "the meal to end", 1)
            print(f"PASS in the evening they ate of it: {had} pieces before, {meat()['cooked']} after", flush=True)
            s.do("time set 9", "time set")
        # With enough of it nobody goes.
        for goods in ("redmeat-raw", "packeddirt", "drygrass", "stone-"):  # So that there is room.
            s.host(f"take {finds} {goods}")
        s.host(f"fill {finds} redmeat-cooked:40")
        wait(lambda: not any(a.startswith(("Hunting", "Cutting up", "Taking a spear")) for a in look().values()), 400, "them to come home", 1)
        end = time.monotonic() + 120
        while time.monotonic() < end:
            assert not any(a.startswith(("Hunting", "Taking a spear")) for a in look().values()), told
            time.sleep(2)
        assert s.host(f"chest {visitor}") == theirs, ("Somebody used the chest of the visitor (#480).", theirs, s.host(f"chest {visitor}"))
        print("PASS nobody touched the chest of the visitor", flush=True)
        left = [c for c in herd() if c.startswith("deer-fallow-adult")]
        assert len(left) >= 2, left
        spears = {k: n for k, n in s.host(f"chests {area}").items() if "spear-generic-flint" in k}
        assert spears, "The spear is gone."
        print(f"PASS with enough food nobody goes hunting, {len(left)} deer are left, and the spear is back: {spears}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4) or sys.argv[3:] not in ([], ["roast"], ["two"]):
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world with a camp.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], sys.argv[3:] == ["roast"], sys.argv[3:] == ["two"])

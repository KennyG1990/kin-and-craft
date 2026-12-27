"""Live trial: the chest of a house is full of what that house does not take, and what it lacks lies in another one (#513).

    python -B tests/live/crammed.py <folder with SocietySim.Cli.dll> <saved world>

In the saved world everybody walks to and fro with ten logs of maple. The house lacks a ridge of birch, earth and a floor. Its chest is
full of dry grass, and the boards and the earth lie in the chest next to it. Nobody helps them. They make room, bring what is there,
and the house gets done.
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


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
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
        chests = s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-")

        def goods():
            """All that lies in their chests or is in their packs, and where the grass lies."""
            lies = {c: Counter(s.host(f"chest {c}")) for c in chests}
            return sum(lies.values(), Counter()) + sum((Counter(p["Pack"] or {}) for p in near(s, at)), Counter()), lies
        before, lies = goods()
        house = max(lies, key=lambda c: lies[c]["slantedroofing-birch-east-free"])
        assert lies[house]["drygrass"] > 200 and not lies[house]["plank-birch"] and before["plank-birch"] > 200, lies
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

        def roomy():
            has = look()
            # A stack of it may stay once there is room again.
            return has.get("drygrass", 0) <= 64 and "slantedroofingridge-thatch-ns-free" not in has
        wait(roomy, 400, "the grass to go out of that chest", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s {lies[house]['drygrass'] - s.host(f'chest {house}').get('drygrass', 0)} grass and the ridges of thatch are out of the chest of the house", flush=True)
        maple = 0

        def done():
            nonlocal maple
            maple = max(maple, look().get("log-placed-maple-ud", 0))
            return beds() > had
        wait(done, 2400, "the house to be done", 2)
        now, _ = goods()
        lost = {c: (before[c], now[c]) for c in ("stone-granite", "stone-peridotite", "flint", "slantedroofingridge-thatch-ns-free", "seeds-cabbage", "seeds-carrot") if now[c] < before[c]}
        assert not lost and now["drygrass"] > before["drygrass"] - 24, (lost, before["drygrass"], now["drygrass"])
        assert maple <= 2 and len(full) <= 3, (maple, full)
        print(f"PASS after {time.monotonic() - began:.0f} s the house is done, out of boards that lay there: {before['plank-birch']} before, {now['plank-birch']} now. "
              f"Nothing is lost, nobody brought maple for a roof of birch, and somebody stood at a full chest {len(full)} times", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit("Give the folder that holds SocietySim.Cli.dll, and the saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

"""Live trial: somebody who runs from a drifter does not run down into a cave (#705).

    python -B tests/live/cave.py <folder with SocietySim.Cli.dll> [rounds]

In the world with this seed a camp stood beside a hill with a cave below it. Two holes lead into it. On the first evening the butcher ran
down there from a drifter, and more of them were inside. Here a player founds a village where that camp was, and hires a wood cutter.
They stand at the same place, and a drifter comes from one side after the other. They have to get away from it, and stay on the open ground.
Most of the time they get no farther from the middle of the village than they were, unless the drifter comes from there.
"""
from pathlib import Path
import math
import sys
import time

import newcomers
from ropehire import Hires
from server import FOUNDER, ROOT, wait

HOME, PORT, DRIFTER = ROOT / "run/cave", 48214, "game:drifter-normal"
SEED, CAMP = 27612, (512106, 511367)
SPOT, DEEP = (512099, 115, 511398), 108  # Where they were when it came. The cave begins below that height.


def main(engine, rounds=8):
    newcomers.SEED = SEED
    s = Hires(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 0}', "utf-8")
    try:
        s.start()
        x, z = CAMP
        s.host(f"load {x - 48},{z - 48} {x + 48},{z + 48}", 180)
        middle = (x, s.host(f"lay {x},{z} 0 1")[0][0] + 1, z)
        s.join(FOUNDER, middle, "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 10", "time set")
        s.host("rain 0")
        s.host("peace")
        hollow = 12 * 10 * 17 - sum(s.host("tally 512084,99,511384 512095,108,511400").values())
        assert hollow > 400, f"This is another land, with only {hollow} blocks of air below the hill"
        assert s.page(FOUNDER, "found", "Oak")["Village"] == "Oak"
        s.do("villagepact newcomer off", "Nobody new comes to Oak.")
        s.put_up((x + 6, z), (x - 6, z), (x, z + 6))
        bed = (x + 2, s.host(f"lay {x + 2},{z + 2} 0 1")[0][0] + 1, z + 2)
        assert s.host("bed %d,%d,%d" % bed) == "BlockEntityBed"
        name = s.take_on("arborist", middle)
        who = next(p for p in s.host("people") if p["Name"] == name)
        print(f"  {name} stands at {SPOT}", flush=True)
        here = lambda: next(p for p in s.host("people") if p["Id"] == who["Id"])  # noqa: E731
        s.do("time set 8:00")  # At night other monsters come, and nobody calms down.
        down, ran, homewards = [], 0, 0
        off = math.dist((SPOT[0], SPOT[2]), CAMP)
        for n in range(int(rounds)):
            way = 2 * math.pi * n / int(rounds)
            s.host(f"bring {who['Id']} {SPOT[0]},{SPOT[1]},{SPOT[2]}")
            x, z = SPOT[0] + round(7 * math.cos(way)), SPOT[2] + round(7 * math.sin(way))
            y = int(s.host(f"tops {x},{z} 0")[0][0].split()[0])
            foe, began, low, far, seen, went = s.host(f"spawn {DRIFTER} {x},{y + 1},{z}"), time.monotonic(), 999, 0, set(), []
            while time.monotonic() - began < 20:
                p = here()
                low, far = min(low, p["Y"]), max(far, math.dist((p["X"], p["Z"]), (SPOT[0], SPOT[2])))
                seen.add((p["Now"]["activity"] or "").split(" a surface")[0])
                if not went or math.dist(went[-1][:3], (p["X"], p["Y"], p["Z"])) >= 1.5:
                    went.append((round(p["X"], 1), round(p["Y"], 1), round(p["Z"], 1), (p["Now"]["activity"] or "")[:12]))
                time.sleep(.4)
            s.host("gone " + foe)
            runs, ends = any(a.startswith("Running from") for a in seen), math.dist((went[-1][0], went[-1][2]), CAMP)
            ran += runs
            homewards += runs and ends <= off + 2
            down += [n] if low < DEEP else []
            if low < DEEP:
                print("     " + " ".join(f"{a:.1f},{b:.1f},{c:.1f}{' ' + what if n == 0 or what != went[n - 1][3] else ''}" for n, (a, b, c, what) in enumerate(went)))
                x, y, z = (math.floor(v) for v in min(went, key=lambda w: w[1])[:3])
                print(f"     The land at {x},{y},{z} and around: {s.host(f'roofed {x},{y},{z}')}")
            print(f"  {n + 1}. From {x - SPOT[0]:+d},{z - SPOT[2]:+d}: they got {far:.0f} blocks away, and as low as {low:.0f}. From the middle it was {off:.0f} blocks, and is {ends:.0f}. {', '.join(sorted(seen))[:150]}", flush=True)
            wait(lambda: not (here()["Now"]["activity"] or "").startswith(("Running", "Looking out", "Nowhere")), 150, "them to calm down", 1)  # They wait up to 90 s while something stays where they ran from, and more comes out of the shaft.
        assert ran >= int(rounds) / 2, f"They ran only {ran} times"
        assert not down, f"In {len(down)} of {rounds} rounds they ran down into the cave"
        assert homewards >= ran / 2, f"Only {homewards} of {ran} times they stayed as close to the middle of the village as they were"
        print(f"PASS in {rounds} rounds, with the drifter from every side, they ran {ran} times and never down into the cave", flush=True)
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

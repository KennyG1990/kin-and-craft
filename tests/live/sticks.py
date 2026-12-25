"""Live trial: a smith who gathers sticks brings them home, and nobody keeps anything in their pack for ever (#419).

    python -B tests/live/sticks.py <folder with SocietySim.Cli.dll> [seed]

Everybody in this camp is a smith, except for the builder and the wood cutter. The trial lays sticks on the ground, and the chests hold
enough of everything else. A stick is also a part of what a smith makes, so they once took what they had gathered for their own tools,
came home without it, and could never begin anything again. Then the trial puts something into the pack of somebody who has nothing to do.
"""
import math
from pathlib import Path
import sys
import time

import newcomers
from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/sticks", 47916


def main(engine):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    try:
        s.start()
        s.host("only smith")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        at, _ = wait(lambda: camps(s), 300, "a place", 3)[0]
        visit(s, at)
        here = settled(s, at)
        s.host("peace")
        smiths = {p["Id"]: p["Name"] for p in here if p["Now"]["trade"] == "Smith"}
        if not smiths:  # One camp in four has only a builder and a wood cutter.
            print(f"Only {[p['Name'] for p in here]} live there", flush=True)
            return False
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        chests = [c for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-") if not s.host(f"chest {c}")]
        s.host(f"fill {chests[-1]} log-placed-oak-ud:48 drygrass:64 drygrass:64 drygrass:64 drygrass:64 drygrass:64 drygrass:64 drygrass:64")
        s.host(f"fill {chests[-1]} stone-granite:64 stone-granite:64 flint:64 clay-blue:64 clay-blue:64")
        rows, laid = s.host(f"lay {x},{z} 34 1"), 0
        for a in range(6, 63, 3):
            for b in range(6, 63, 3):
                if 12 < math.hypot(a - 34, b - 34) < 26 and rows[b][a] is not None and laid < 40:
                    s.host("set loosestick-free {0},{1},{2} {0},{1},{2}".format(x - 34 + a, rows[b][a] + 1, z - 34 + b))
                    laid += 1
        print(f"The camp of {[p['Name'] for p in here]}. {list(smiths.values())} are smiths. {laid} sticks lie around", flush=True)
        began, told = time.time(), {}

        def look():
            s.healthy()
            s.host(f"calm {x},{z} 100")
            people = near(s, at)
            for p in people:
                if told.get(p["Id"]) != (now := p["Now"]["activity"]):
                    told[p["Id"]] = now
                    print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            return people
        who = wait(lambda: next((p for p in look() if p["Id"] in smiths and (p["Pack"] or {}).get("stick")), None), 1200, "a smith to gather sticks", 1)
        they = lambda: next(p for p in look() if p["Id"] == who["Id"])  # noqa: E731
        many = [0]

        def home():
            p = they()
            many[0] = max(many[0], (p["Pack"] or {}).get("stick", 0))
            return "without" not in p["Now"]["activity"] and not p["Pack"] and p
        wait(home, 240, f"{who['Name']} to bring the sticks home", 1)
        assert "Coming home without sticks" not in told.values(), told
        print(f"PASS {who['Name']}, a smith, gathered {many[0]} sticks and brought them all home", flush=True)
        # Whoever kept some in an older world is in this state.
        lazy = wait(lambda: next((p for p in look() if p["Id"] in smiths and p["Now"]["job"] in ("done", None, "") and not p["Pack"]), None), 600, "a smith without an order", .5)
        s.host(f"pack {lazy['Id']} stick:1 flint:1")
        again = lambda: next(p for p in look() if p["Id"] == lazy["Id"])  # noqa: E731
        assert again()["Pack"], "Nothing is in the pack."
        wait(lambda: not again()["Pack"], 240, f"{lazy['Name']} to put them away", 1)
        on = wait(lambda: p if (p := again())["Now"]["job"] == "smith" else None, 300, f"{lazy['Name']} to begin something else", 1)
        print(f"PASS {lazy['Name']} put away what was left in the pack, and goes on: {on['Now']['activity']}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)
    return True


if __name__ == "__main__":
    if len(sys.argv) > 2:
        newcomers.SEED = sys.argv[2]
    if not any(main(Path(sys.argv[1]).resolve()) for _ in range(4)):
        raise SystemExit("There was no smith in four camps.")

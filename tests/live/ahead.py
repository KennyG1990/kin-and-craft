"""Live trial: a camp with one free bed and full chests builds its next house, and does not wait for a guest (#364).

    python -B tests/live/ahead.py <folder with SocietySim.Cli.dll> <saved world> [full]

The saved world has a camp of five with three finished houses for two, and everything for the next one lies in its chests. Nobody gives
an order, and nobody new comes. With "full" the chest of the wood cutter has no room for enough logs and grass (#685).
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
from walls import trunk_of

HOME, PORT = ROOT / "run/ahead", 47880


def main(engine, saved, full=""):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        if full:
            s.host("protects 99")  # Without a wall, which would come first.
            x, z = MIDDLE + at[0], MIDDLE + at[2]
            trunk = trunk_of(Path(saved), (x, at[1], z))  # Out of that one the builder works.
            wood = [c for c in s.host(f"find {x - 48},{at[1] - 24},{z - 48} {x + 48},{at[1] + 24},{z + 48} chest-") if c != trunk and any(k.startswith("log-") for k in s.host(f"chest {c}"))]
            for c in wood:
                s.host(f"stuff {c} 3 stone-granite:64")
            print("  In the chests with logs:", {c: s.host(f"chest {c}") for c in wood}, flush=True)
        people = near(s, at)
        print(f"{len(people)} people live there. They want: {sorted({p['Now']['goal'] or '' for p in people})}", flush=True)
        began = time.time()
        def wishes():
            return re.findall(r"wants (a .+?)\.", s.text())
        # A garden and a pen can come first (#486).
        wait(lambda: any(re.match("a house for .+ more", w) for w in wishes()), 2700, "them to want another house", 2)
        print(f"PASS after {time.time() - began:.0f} s they want another house, with one bed free. What they wanted: {wishes()}", flush=True)
        since = time.time()
        wait(lambda: any((p["Now"]["goal"] or "").startswith("gather") for p in near(s, at)), 240, "them to gather for it", 2)
        print(f"PASS after {time.time() - began:.0f} s they gather for it", flush=True)
        told = {}
        while time.time() - since < 420:
            for p in near(s, at):
                if told.get(p["Name"]) != (now := p["Now"]["activity"]):
                    told[p["Name"]] = now
                    print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now}", flush=True)
            time.sleep(2)
        s.healthy()
        assert len(re.findall(r"wants a house for .+ more", s.text())) == 1, "They want more than one house at once."
        print("PASS they want no other house besides it", flush=True)
        (HOME / "report.json").write_text(json.dumps(dict(at=at, people=len(people))), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:4])

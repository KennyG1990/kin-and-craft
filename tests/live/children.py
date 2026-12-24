"""Live trial: children of two ages stand beside grown-ups, dressed, and walk (#284).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/children.py run/local-01/engine

It takes pictures from the front, from the side and from the back. Look at them: clothes have to sit on the body, and nothing
may stick out.
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait

FIELD = (50, 3, 40)
ROW = ["baby-girl", "child-small-girl", "child-small-boy", "child-older-girl", "child-older-boy", "resident-greta"]


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.command("gamemode creative", "")
        x, y, z = FIELD
        s.aim((x + .5, y + 1, z + .5), (x + .5, y, z + 6.5))
        for row in range(2):
            for n, code in enumerate(ROW):
                s.command(f"entity spawnat villagersample:{code} 1 ={x + 1.6 * n - 3:.1f} ={y} ={z - 3 * row + .5} 0", "")
        time.sleep(6)
        s.api("command", {"text": ".testhud", "wait_ms": 750})
        seen = {code: s.api("entities?code=villagersample:" + code)["server"] for code in ROW}
        assert all(len(found) == 2 for found in seen.values()), seen
        for name, (east, up, south) in dict(front=(0, .3, 4.5), back=(0, .3, -7), left=(-6, .5, 2), near=(-1.8, 0, 2.6), baby=(-3.6, 0, 2.0), above=(0, 3, 4)).items():
            s.aim((x + .7 + dict(near=-2.2, baby=-3.7).get(name, 0), y + (.2 if name == "baby" else .8), z + .5), (x + .7 + east, y + up, z + .5 + south))
            s.photo("children-" + name)
        # A baby lies on its back in a bed, with the head on the pillow, whichever way the bed is turned.
        s.command(f"testsite cradle:{x},{z + 12}", "Four babies.")
        time.sleep(4)
        for n in range(4):
            s.aim((x + 3 * n + .5, y + .5, z + 12.5), (x + 3 * n + .9, y + .75, z + 13.6))
            s.photo(f"children-bed-{n}")
        s.healthy()
        s.stop()
    print("PASS children of both ages stand in the game. Pictures in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

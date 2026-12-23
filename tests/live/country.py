"""Live trial on natural ground: seven villagers live and work in a survival world with hills, forests and ore (#165).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/country.py run/local-01/engine

The world is the same every time, and so is the place. Beds and workplaces stand on the nearest natural ground where
they fit, and nothing is levelled. The wood cutter fells a tree that grew there. Add "look" to see the land only, and
"here" to settle where the game puts the player, which is somewhere else each time.
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session
from village import begin, delivered, enough, hire, places, settled, work


HOME = 511981.5, 118, 511982.5


def settle(s):
    """Returns the places of each kind: where it is, where the player can stand, and where a villager can appear."""
    text = s.command("testsite settle", "Settled: ")
    found = {}
    for kind, spots in re.findall(r"(\w+) (-?\d+(?: -?\d+)*)", text.split("Settled: ")[1]):
        numbers = [int(n) for n in spots.split()]
        assert len(numbers) == 9, (kind, numbers)
        found.setdefault(kind, []).append([tuple(numbers[n:n + 3]) for n in (0, 3, 6)])
    return found


def middle(spot):
    return spot[0] + .5, spot[1], spot[2] + .5


def main(simulation, only=None):
    began = time.monotonic()
    with Session(simulation, [ROOT / "tests/live/Country", ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("gamemode creative", "")
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        if only != "here":
            s.api("teleport", dict(zip("xyz", HOME)))
            time.sleep(5)
        land = s.command("testsite survey", "Seed")
        print("  " + land, flush=True)
        s.photo("land")
        if only == "look":
            spot = s.api("player")["pos"]
            for n, (dx, dz) in enumerate(((20, 0), (0, 20), (-20, 0), (0, -20))):
                s.api("look", dict(x=spot["x"] + dx, y=spot["y"], z=spot["z"] + dz))
                time.sleep(1)
                s.photo(f"land-{n}")
            print("  " + json.dumps(settle(s)), flush=True)
            s.photo("settled")
            s.stop()
            return
        found = settle(s)
        heights = [spot[0][1] for spots in found.values() for spot in spots]
        print(f"  the village stands between {min(heights)} and {max(heights)} high", flush=True)
        crowd = hire(s, [(bed, middle(stand), middle(spot)) for bed, stand, spot in found["bed"]])
        home = settled(s, crowd)
        s.photo("settled")
        begin(s, crowd)
        most = work(s, crowd)
        delivered(s, crowd, home, False)
        assert places(s) == home, (places(s), home)
        print("PASS everyone delivered on natural ground and kept their workplace", flush=True)
        enough(s, crowd)
        s.healthy()
        s.stop()
    waits = {f"{one['trade']} {one['who'][1]}": one["waits"] for one in crowd if one["waits"]}
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, land=land, found=found, workplaces=list(home),
        crowd=crowd, most=most, minutes=round((time.monotonic() - began) / 60, 1)), indent=2), "utf-8")
    print(f"PASS at most {most} worked at the same moment. Had to wait: {waits or 'nobody'}", flush=True)
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3) or sys.argv[2:] not in ([], ["look"], ["here"]):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, and look to see the land only.")
    try:
        main(Path(sys.argv[1]), *sys.argv[2:])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

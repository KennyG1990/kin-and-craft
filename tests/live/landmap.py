"""Pictures of the map of the land, in the game of a player: a camp on natural ground, zones, and what a click tells.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/landmap.py <engine folder> <folder for the pictures> [minutes that the camp works before]

First as a guest, who sees the ground and the border only. Then the player gets a rank there, and draws and changes zones with the mouse.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from editor import ROOT, Refused, Session, country, wait
from page import page, shown

MIDDLE = 512000


def main(simulation, out, minutes=0):
    out = Path(out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [country(ROOT), ROOT / "tests/live/Site"]) as s:
        def keep(name):
            time.sleep(1.5)
            s.photo(name)
            shutil.copy2(s.out / f"{name}.png", out)
            print("  picture", name, flush=True)

        def lines():
            return shown(s)[0]
        s.command("gamemode spectator", "")
        camps = lambda: re.findall(r"(-?\d+), (-?\d+), (-?\d+) \(([^)]*)\)", s.command("villagepact camps", ""))  # noqa: E731
        x, y, z = (int(n) for n in wait(camps, 600, "the mod to choose a place for a camp")[0][:3])
        s.api("teleport", dict(x=x + MIDDLE, y=y + 25, z=z + MIDDLE))
        s.command("time set 8", "")
        wait(lambda: " people" in camps()[0][3], 240, "the people of the camp")
        print("  communities:", camps(), flush=True)
        end = time.monotonic() + 60 * minutes + 20
        while time.monotonic() < end:
            time.sleep(5)
            s.healthy()

        page(s, "map", answer="Opened.")
        began = time.monotonic()
        try:
            wait(lambda: "land" in shown(s)[1].split(), 40, "the map")
        except TimeoutError:
            for name in ("client-main.log", "client-debug.log", "server-main.log", "server-debug.log"):
                print(name, [line for line in (s.out / "data/Logs" / name).read_text("utf-8", "replace").splitlines() if "the map of the land" in line][-3:], flush=True)
            raise
        print(f"  the map is there after {time.monotonic() - began:.1f} s: {lines()[-200:]}", flush=True)
        keep("map-guest")
        page(s, "close", answer="Clicked.")
        print("  " + s.command("testsite helps", "Helps"), flush=True)
        time.sleep(1)
        page(s, "map", answer="Opened.")
        wait(lambda: "land" in shown(s)[1].split() and "Draw" in lines(), 20, "the map of somebody with a rank")
        time.sleep(4)
        keep("map-whole")

        # The list beside it: look, mark, nine kinds, and the rubber.
        def tool(n):
            page(s, "zones", f"at .5 {(n + .5) / 12:.4f}", answer="Clicked.")
            time.sleep(.6)
        tool(2)
        page(s, "land", "at .30 .30 .46 .50", answer="Clicked.")
        tool(4)
        page(s, "land", "at .56 .30 .68 .44", answer="Clicked.")
        tool(6)
        page(s, "land", "at .40 .60 .60 .74", answer="Clicked.")
        time.sleep(1.5)
        keep("map-zones")
        tool(1)
        page(s, "land", "at .20 .55 .34 .70", answer="Clicked.")
        time.sleep(1)
        assert "are marked" in lines(), lines()
        page(s, "land", "right .27 .62", answer="Clicked.")
        keep("map-menu")
        page(s, "land", "at .27 .62", answer="Clicked.")  # Closes it. What is below the mouse there is the word above the list.
        tool(0)
        page(s, "land", "at .38 .40", answer="Clicked.")
        time.sleep(1)
        print("  A click:", lines()[-260:], shown(s)[1:], flush=True)
        page(s, "land", "wheel 6 .5 .5", answer="Turned.")
        keep("map-close")
        page(s, "land", "at .5 .5", answer="Clicked.")
        time.sleep(1)
        print("  A click in the middle:", lines()[-260:], shown(s)[1:], flush=True)
        keep("map-clicked")
        # What a building says when somebody clicks on it, and what a plot outside of the border costs.
        page(s, "whole", answer="Clicked.")
        time.sleep(1)
        for kind in ("home", "store", "garden"):
            if "Clicked." in page(s, "land", "on " + kind):
                time.sleep(2)
                print(f"  The {kind}:", lines()[-400:], shown(s)[1:], flush=True)
                keep("map-" + kind)
            else:
                print(f"  No {kind} stands yet", flush=True)
        page(s, "land", "on plot", answer="Clicked.")
        time.sleep(1.5)
        print("  A plot:", lines()[-260:], shown(s)[1:], flush=True)
        keep("map-plot")
        page(s, "whole", answer="Clicked.")
        keep("map-whole-again")
        s.healthy()
    print("PASS look at the pictures", flush=True)


if __name__ == "__main__":
    try:
        main(Path(sys.argv[1]).resolve(), sys.argv[2], *map(float, sys.argv[3:]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

"""Live trial (#561, #445 solo smoke): builder selects rammed earth for walls when stocked as the largest wall stack.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/wallkinds.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from house import DOOR, THEA, YARD, block, follow, plan, view
from timber import hire


def main(simulation):
    parts = plan()
    wall_spots = [p[:3] for p in parts if p[3] == "wall"]
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "wallkinds", THEA, "builder stay", "Building")
        ground = (DOOR[0], DOOR[1] - .45, DOOR[2])
        s.choose(ground, (DOOR[0] + .5, 3, DOOR[2] + 3.5), "villagepact house", "The small house can stand here.")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command(f"villagepact build {who[1]}", "Building the small house.")

        def rammed_count():
            return sum(1 for c in wall_spots if block(s, *c)["block"] == "game:rammed-light-plain")

        follow(s, lambda now: rammed_count() >= 8, 240, "at least 8 rammed-earth wall blocks")
        built = rammed_count()
        view(s, "wallkinds-rammed")
        print(f"PASS builder placed {built} game:rammed-light-plain wall blocks", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(
        json.dumps(dict(editor=s.facts, world=s.world, rammed_walls=built), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

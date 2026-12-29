"""Live trial (#560): a builder puts iron fence bars across a 2-deep flowing brook from the planks above.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/brookgrate.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import THEA, YARD, block, follow
from timber import hire


def has_water(info):
    text = json.dumps(info).lower()
    return "water" in text


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "brook", THEA, "builder stay", "Building")
        wait(lambda: has_water(block(s, 512046, 1, 512030)) and has_water(block(s, 512046, 2, 512030)), 20, "water to flow into brook grate channel")
        print("PASS brook water flowing at grate line", flush=True)

        s.choose((512041, 2.55, 512030), (512039.5, 3, 512030.5), "villagepact house brook-grate", "The brook grate can stand here.")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command(f"villagepact build {who[1]}", "Building the brook grate.")

        follow(s, lambda now: now.get("activity") == "Finished the brook grate", 240, "the builder to finish the brook grate")
        wrong_bars = []
        dry_grate = []
        dry_down = []
        for x in range(512042, 512051):
            for y in (1, 2):
                info = block(s, x, y, 512030)
                if not info["block"].startswith("game:ironfence-base-"):
                    wrong_bars.append((x, y, info["block"]))
                fluid = s.command(f"testsite fluid:{x},{y},512030", "Fluid")
                if "water" not in fluid.lower():
                    dry_grate.append((x, y, fluid))
            down = s.command(f"testsite fluid:{x},1,512031", "Fluid")
            if "water" not in down.lower():
                dry_down.append((x, 1, down))
        assert not wrong_bars, f"Missing iron fence bars: {wrong_bars[:6]}"
        assert not dry_grate, f"Water vanished at grate cells: {dry_grate[:4]}"
        assert not dry_down, f"Water stopped downstream: {dry_down[:4]}"
        print("PASS all 18 iron fence bars stand in the 2-deep brook and water still flows through and downstream", flush=True)

        s.aim((512046.5, 2.0, 512030.5), (512046.5, 4.5, 512033.5))
        s.photo("brookgrate-done")
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, bars=18), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

"""Live trial (#578): a builder builds a farm fold and hay barrack using wattle, dry stone, hay, henbox, small trough and stairs.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/farmparts.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session
from house import THEA, YARD, block, follow
from timber import hire

REQUIRED = (
    "game:wattle-sticks-",
    "game:wattlegate-sticks-",
    "game:drystonefence-granite-",
    "game:hay-normal-ud",
    "game:hay-normal-ns",
    "game:henbox",
    "game:trough-genericwood-small-ns",
    "game:plankstairs-oak-",
)


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "farmfold", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        s.choose((512044, 2.55, 512030), (512044.5, 3, 512033.5), "villagepact house farm-fold", "The farm fold can stand here.")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command(f"villagepact build {who[1]}", "Building the farm fold.")
        follow(s, lambda now: now.get("activity") == "Finished the farm fold", 240, "the builder to finish the farm fold")

        found = set()
        for x in range(512040, 512049):
            for y in range(3, 6):
                for z in range(512025, 512033):
                    found.add(block(s, x, y, z)["block"])
        missing = [prefix for prefix in REQUIRED if not any(code.startswith(prefix) for code in found)]
        assert not missing, f"Missing built farm fold parts: {missing} (found={sorted(found)})"
        print("PASS farm fold built with all required farm parts:", list(REQUIRED), flush=True)

        s.aim((512044.5, 4.0, 512028.0), (512051.5, 5.5, 512035.5))
        s.photo("farmparts-done")
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, parts=list(REQUIRED)), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

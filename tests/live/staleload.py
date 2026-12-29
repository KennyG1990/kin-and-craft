"""Live trial (#559): builder facing a missing roof with a solid due foothold reports missing parts instead of walking with a useless cobblestone load, and completes cleanly once stocked.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/staleload.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import DOOR, THEA, YARD, follow
from timber import hire, resident


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "staleload", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        s.choose((DOOR[0], 2.55, DOOR[2]), (DOOR[0] + .5, 3, DOOR[2] + 4.5), "villagepact house stale-tower", "The stale tower can stand here.")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command(f"villagepact build {who[1]}", "Building the stale tower.")

        # Wait until the 27 cobblestone + 1 door finish and the builder reports missing upper roof cleanly (leaving stand=[]).
        follow(s, lambda now: any("still needs" in (now.get(k) or "") for k in ("activity", "lacking", "builderProblem")), 240, "builder to finish lower walls and report missing roof")
        wait(lambda: resident(s, who)[1].get("job") != "builder", 60, "builder active order to stop cleanly")
        res = s.command("testsite placefoothold", "Foothold at")
        print(" ", res, flush=True)

        # Let autonomous OwnWork/LookForWork tick against the solid foothold + cobblestone-only chest and verify zero "I cannot get any further" fault.
        time.sleep(12)
        wait(lambda: any("still needs" in (resident(s, who)[1].get(k) or "") for k in ("activity", "lacking", "builderProblem")), 45, "builder to report missing roof cleanly")
        log = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        assert "I cannot get any further" not in log, "Builder walked out with non-actionable cobblestone load!"

        # Stock roof + remaining finish parts and verify full completion.
        s.command("testsite restockroof", "Site ready.")
        follow(s, lambda now: now.get("activity") == "Finished the stale tower", 240, "stale tower completion after roof stock")
        s.aim((DOOR[0] - 1.0, 7.0, DOOR[2] - 2.0), (DOOR[0] - 7.0, 9.0, DOOR[2] + 9.0))
        s.photo("staleload-done")
        print("PASS solid foothold and missing roof produced clean lacking message (zero stale-load fault) and finished once stocked", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, foothold=res), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

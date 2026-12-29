"""Live trial: a sunken cellar with stairs directly behind its outer door is mapped (#577).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/staircellar.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from timber import arrive

ENNO = "kinandcraft:resident-enno"


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512042.5, 4.0, 512010.5), (512042.5, 4.0, 512006.5))
        s.command("testsite staircellar", "Site ready.")
        arrive(s, ENNO, x=512046.5, z=512007.5)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")

        def mapped():
            reply = s.command("villagepact map", "")
            return reply if "no buildings" not in reply.lower() and "looking at its buildings" not in reply.lower() else None

        reply = wait(mapped, 45, "village map to recognize sunken cellar with stairs behind outer door")
        assert "no buildings" not in reply.lower(), reply
        report["map"] = reply
        s.aim((512042.5, 4.0, 512010.5), (512040.5, 4.2, 512005.5))
        s.photo("staircellar-map")
        s.healthy()
        s.stop()
        print("PASS cellar with stairs immediately behind outer door detected:", reply, flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

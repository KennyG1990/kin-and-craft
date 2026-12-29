"""Live trial (#611, #612, #614, #618, #641): verifies cut-corner roofline without hanging cellar eaves,
gable wall kept closed behind covered-gallery post, and live Assembler accept/refuse rules.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/modulefixes.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")

        placed = json.loads(s.command("testsite batch11_place", "cutCornerPos1"))
        print("  Placed Batch 11 assemblies:", placed, flush=True)
        assert placed["refused618"] is True, placed
        assert placed["accepted641"] is True, placed
        assert placed["refused614"] is True, placed

        time.sleep(1.5)
        checked = json.loads(s.command("testsite batch11_check", "gableBehindPostBlock"))
        print("  Checked Batch 11 assemblies:", checked, flush=True)
        assert checked["cutCorner1Air"] is True and checked["cutCorner2Air"] is True, checked
        assert checked["roundHallRoofCount"] > 0, checked
        assert "log" in checked["postBlock"] or "post" in checked["postBlock"], checked
        assert checked["gableBehindPostBlock"] != "game:air" and "glass" not in checked["gableBehindPostBlock"], checked
        assert "glass" in checked["unobstructedGableBlock"], checked

        s.command("gamemode spectator", "")

        # #611 camera: frame octagonal round-hall cut corner and clean roofline over empty corner cell.
        c1x, c1y, c1z = placed["cutCornerPos1"]
        s.aim((c1x + 3.5, c1y + 0.5, c1z + 3.5), (c1x - 7.5, c1y + 4.5, c1z - 7.5))
        s.photo("module-611-cutcorner")

        # #612 camera: frame covered-gallery post in front of the closed north gable wall of empty-hall.
        gx, gy, gz = placed["gableBehindPostPos"]
        s.aim((gx + 0.5, gy + 0.2, gz + 0.5), (gx - 6.0, gy + 1.5, gz - 6.0))
        s.photo("module-612-gablepost")

        print("PASS #611 cut-corner roof clean, #612 gable behind post kept wall (opposite gable glass), #614/#618 refused, #641 mound accepted", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, placed=placed, checked=checked), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

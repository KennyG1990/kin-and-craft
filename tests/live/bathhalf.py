"""Live trial (#617): elevated bath-house joined to split-stair retains all 9 water blocks inside its stone basin with zero leaks.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/bathhalf.py run/local-gemini/engine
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

        placed = json.loads(s.command("testsite bathhalf_place", "waterCount"))
        print("  Placed elevated bath-house:", placed, flush=True)
        assert placed["waterCount"] == 9 and placed["sampleWater"], placed

        time.sleep(3.5)
        checked = json.loads(s.command("testsite bathhalf_check", "waterIntact"))
        print("  Fluid & stone support check:", checked, flush=True)
        assert checked["expected"] == 9, checked
        assert checked["waterIntact"] == 9, checked
        assert checked["supportedByStone"] == 9, checked
        assert checked["leakedBelow"] == 0, checked

        bx0, bx1, bz0, bz1 = placed["bounds"]
        wx, wy, wz = placed["sampleWater"]
        s.aim((wx + 0.5, wy + 0.5, wz + 0.5), (bx0 - 6.5, 3.0, (bz0 + bz1) * 0.5))
        s.photo("bathhalf-built")
        s.aim((wx + 0.5, wy + 0.5, wz + 0.5), (bx1 + 6.5, 3.0, bz1 + 4.5))
        s.photo("bathhalf-wing")

        print(f"PASS elevated bath-house retained {checked['waterIntact']}/9 water blocks on {checked['supportedByStone']}/9 solid stone supports (leakedBelow=0)", flush=True)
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

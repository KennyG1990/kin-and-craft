"""Live trial (#565): placing small-house within < 2 free blocks of a goat pen refuses, >= 2 free blocks succeeds, and sheep-only pen allows adjacent build.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/goatpen.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session
from house import THEA
from timber import arrive, join


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512050.5, 4.0, 512028.0), (512050.5, 6.0, 512036.0))
        s.command("testsite goatpen", "Site ready.")

        who = arrive(s, THEA, x=512070.5, z=512023.5)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        join(s, who, "builder stay", "Building", (512072, 3, 512021), stand=(512072.5, 3, 512023.5))

        # Goat pen east fence at x=512040 (interior eastmost x=512039). Small-house west eave is doorX - 3.
        # 0 free blocks (west eave at x=512041 -> doorX=512044) -> refused
        s.choose((512044, 2.55, 512030), (512044.5, 3, 512034.5), "villagepact house small-house", "too close to a pen for goats or deer", refused=True)
        # 1 free block (west eave at x=512042 -> doorX=512045) -> refused
        s.choose((512045, 2.55, 512030), (512045.5, 3, 512034.5), "villagepact house small-house", "too close to a pen for goats or deer", refused=True)
        # 2 free blocks outside goat fence (west eave at x=512043 -> doorX=512046) -> accepted!
        s.choose((512046, 2.55, 512030), (512046.5, 3, 512034.5), "villagepact house small-house", "The small house can stand here.")

        # Sheep-only control pen west fence at x=512062; small-house east eave is doorX + 3 -> doorX=512058 (0 free blocks) -> allowed!
        s.choose((512058, 2.55, 512030), (512058.5, 3, 512034.5), "villagepact house small-house", "The small house can stand here.")

        s.aim((512048.0, 4.0, 512028.0), (512051.0, 7.5, 512038.0))
        s.photo("goatpen-done")
        print("PASS goat pen enforces >= 2 free blocks while sheep-only control allows adjacent house placement", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

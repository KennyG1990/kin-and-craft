"""Live trial (#597): a 24x6 open-sided roofed workshop is recognized as a single Shelter on the village map.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/longshelter.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from rooms import cells, rooms, seen
from timber import PERSON, arrive


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512042.5, 4.0, 512012.5), (512042.5, 4.5, 512022.5))
        s.command("testsite longshelter", "Site ready.")
        arrive(s, PERSON, x=512060.5, z=512020.5)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        rooms(s, "open")

        def found_shelter():
            known = seen(s)
            for b in known:
                for r in b["Rooms"]:
                    if (r["Cover"] or "").lower() != "shelter":
                        continue
                    floor = cells(r)
                    if (512032, 3, 512012) in floor and (512052, 3, 512012) in floor:
                        return b, r
            return None

        building, room = wait(found_shelter, 60, "village map to recognize the 24x6 open shelter")
        span = max(c[0] for c in cells(room)) - min(c[0] for c in cells(room)) + 1
        print(f"PASS 24x6 open shelter recognized as single {room['Cover']} room (span={span}, kinds={room['Kinds']})", flush=True)
        reply = s.command("villagepact map", "")
        print("  Map:", reply, flush=True)
        s.photo("longshelter-map")
        rooms(s, "close")
        s.aim((512042.5, 4.2, 512012.5), (512022.5, 6.5, 512023.5))
        s.photo("longshelter-view")
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, span=span, cover=room["Cover"]), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

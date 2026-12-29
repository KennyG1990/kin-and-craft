"""Live trial (#606): two identical crooked passages rotated 90 degrees split into identical rooms on the village map.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/crookedrooms.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from rooms import cells, rooms, seen
from timber import PERSON, arrive


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512042.5, 4.0, 512012.5), (512042.5, 4.5, 512026.5))
        s.command("testsite crooked", "Site ready.")
        arrive(s, PERSON, x=512060.5, z=512020.5)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        rooms(s, "open")

        def three_found():
            known = seen(s)
            return known if len(known) >= 3 and all(len(b["Rooms"]) > 1 for b in known[:3]) else None

        known = wait(three_found, 60, "village map to recognize all three rotated crooked passages")
        sigs = [sorted(len(cells(r)) for r in b["Rooms"]) for b in known[:3]]
        links = [sorted(l["Kind"] for l in b.get("Links", [])) for b in known[:3]]
        print("  Passage room sizes:", sigs, flush=True)
        assert len(known) == 3, f"Expected 3 buildings, got {len(known)}"
        assert sigs[0] == sigs[1] == sigs[2], f"Rotated crooked passages split differently: {sigs}"
        assert links[0] == links[1] == links[2], f"Rotated crooked links differ: {links}"
        s.photo("crookedrooms-map")
        rooms(s, "close")
        print(f"PASS all three rotated crooked passages split identically: {sigs[0]}", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, sizes=sigs), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

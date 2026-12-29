"""Live trial (#555): clogged non-timber items leave the arborist store to an empty camp/house chest with zero item loss, and the arborist resumes felling trees.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/arborstore.py run/local-gemini/engine
"""
from collections import Counter
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import block

ARBOR_STORE = (512068, 3, 512017)
EMPTY_DEST = (512072, 3, 512017)
EXPECTED_CLUTTER = Counter({
    "game:soil-medium-none": 320,
    "game:stone-granite": 256,
    "game:gravel-granite": 192,
    "game:flint": 64,
})


def chest_counts(s, pos):
    slots = block(s, *pos)["inventory"]["slots"]
    c = Counter()
    for sl in slots:
        if sl["count"]:
            c[sl["code"]] += sl["count"]
    return c


def total_non_timber(s):
    all_c = chest_counts(s, ARBOR_STORE) + chest_counts(s, EMPTY_DEST)
    return Counter({k: all_c[k] for k in EXPECTED_CLUTTER if all_c[k]})


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 22", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512068.5, 3.5, 512017.5), (512068.5, 6.0, 512025.0))
        s.command("testsite arborstore", "Site ready.")

        # Wait until the autonomous camp hires both members and the arborist settles its store chest (512068, 3, 512017).
        def settled():
            info = s.command("testsite campworkplaces", "")
            return "(arborist)" in info and "512068,3,512017" in info
        wait(settled, 60, "camp arborist to settle forestry store chest")

        # Clog arborist store with 14 stacks of dirt/stones/gravel/flint (2 free slots < Tight=4), then start morning work.
        s.command("testsite clogstore", "Site ready.")
        assert total_non_timber(s) == EXPECTED_CLUTTER
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.5", "")

        # Wait for non-timber items to start moving into EMPTY_DEST AND for arborist to fell tree & store pine logs.
        def unblocked_and_felled():
            dest_c = chest_counts(s, EMPTY_DEST)
            store_c = chest_counts(s, ARBOR_STORE)
            moved = sum(dest_c[k] for k in EXPECTED_CLUTTER)
            logs = store_c.get("game:log-placed-pine-ud", 0)
            return moved > 0 and logs >= 4

        wait(unblocked_and_felled, 180, "non-timber items moved out of arborist store and pine logs felled")
        # Wait until no villager is currently carrying any non-timber clutter mid-errand so chest conservation check is exact.
        time.sleep(2.0)
        def conservation():
            res = total_non_timber(s)
            return res == EXPECTED_CLUTTER
        wait(conservation, 30, "all non-timber stacks conserved between arborist store and destination chest")

        s.aim((512068.5, 4.0, 512017.5), (512068.5, 7.0, 512026.0))
        s.photo("arborstore-done")
        logs = chest_counts(s, ARBOR_STORE).get("game:log-placed-pine-ud", 0)
        dest_moved = sum(chest_counts(s, EMPTY_DEST)[k] for k in EXPECTED_CLUTTER)
        print(f"PASS moved {dest_moved} clutter items out without loss and stored {logs} pine logs", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, moved=dest_moved, logs=logs), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

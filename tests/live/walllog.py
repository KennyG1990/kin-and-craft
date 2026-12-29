"""Live trial (#706): builder stops in the next palisade log cell when a loose boulder blocks the front cell,
relocates exit, and finishes all 10 logs of the aslant wall cleanly.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/walllog.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import THEA, block
from timber import STAND, entity, hire, resident

CHEST = (512035, 3, 512028)
LOOK = (512043, 3, 512028)
FRONT = (512041, 3, 512028)
LOG_CELLS = [(512040 + i, y, 512028 + i) for i in range(5) for y in (3, 4)]


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "walllog_setup", THEA, "builder stay", "Building")

        # Stand slightly west of LOOK so Facing resolves "west" (turn 0), putting Front[1] at (512041, 3, 512028).
        s.choose((LOOK[0], LOOK[1] - 0.45, LOOK[2]), (LOOK[0] - 1.5, 3.0, LOOK[2] + 0.5),
                 "villagepact house aslant-wall", "The aslant wall can stand here.")

        boulder = json.loads(s.command("testsite walllog_boulder", "footingAtFront"))
        print("  Placed loose boulder at front:", boulder, flush=True)
        assert boulder["boulderAtFront"] is True and boulder["footingAtFront"] is False, boulder

        s.choose(CHEST, (CHEST[0] + 2.5, 3.0, CHEST[2] + 0.5), "villagepact supply", "Selected supply")
        s.aim((512066.5, 3.5, 512019.5), STAND)
        s.command(f"villagepact build {who[1]}", "Building the aslant wall.")
        s.aim((512041.5, 3.5, 512029.5), (512037.0, 3.0, 512023.0))

        seen = []
        visited_log_cell = False

        def done():
            nonlocal visited_log_cell
            now = resident(s, who)[1]
            ent = entity(s, who)
            pos = (int(ent["x"] // 1), int(ent["y"] // 1), int(ent["z"] // 1))
            if (pos[0], pos[2]) == (512040, 512028) and now.get("activity") == "Building the aslant wall":
                visited_log_cell = True
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen or seen[-1] != step:
                seen.append(step)
                print(f"  Thea ({pos[0]},{pos[1]},{pos[2]}):", step, flush=True)
            assert now.get("job") != "blocked", (step, now.get("builderProblem"))
            if now.get("activity") == "Finished the aslant wall" and now.get("job") == "done":
                return True
            time.sleep(1.0)
            return False

        wait(done, 180, "Thea to finish the aslant wall around loose boulder")

        front_blk = block(s, *FRONT)["block"]
        assert front_blk == "game:looseboulders-granite-free", front_blk
        placed = [(c, block(s, *c)["block"]) for c in LOG_CELLS]
        missing = [(c, b) for c, b in placed if b != "game:log-placed-oak-ud"]
        assert not missing, missing
        checked = json.loads(s.command("testsite walllog_check", "logsPlaced"))
        print("  Final walllog check:", checked, "visited_log_cell:", visited_log_cell, flush=True)
        assert checked["boulderAtFront"] is True and checked["logsPlaced"] == 10, checked
        assert checked["relocatedExit"] is not None, checked
        assert checked["relocatedExit"] != [512040, 3, 512028] and checked["relocatedExit"] != list(FRONT), checked

        s.command("gamemode spectator", "")
        s.aim((512041.0, 3.2, 512029.5), (512043.0, 5.5, 512024.5))
        s.photo("walllog-done")

        print(f"PASS all 10 palisade logs built past loose boulder at {FRONT} (visitedLogCell={visited_log_cell})", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(
        json.dumps(dict(editor=s.facts, world=s.world, boulder=boulder, checked=checked, visited_log_cell=visited_log_cell), indent=2),
        "utf-8",
    )
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

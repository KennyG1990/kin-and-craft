r"""Live trial for #535: Builder hitting an emptied supply chest in Survival logs a clean Notification
(never a "Building work stopped" warning or "Village Society Sim suspended" warning).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch19_empty_builder.py run/sim-v61-rc2/engine
"""
from pathlib import Path
import sys
import time

from editor import ROOT, Session, wait
from house import DOOR, THEA, YARD
from timber import hire, resident


def main(simulation):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "yard", THEA, "builder stay", "Building", 12)
        s.command("gamemode survival", "Game mode Survival set.")
        ground = (DOOR[0], DOOR[1] - 0.45, DOOR[2])
        s.choose(ground, (DOOR[0] + 0.5, 3, DOOR[2] + 3.5), "villagepact house", "The small house can stand here.")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command(f"villagepact build {who[1]}", "Building the small house.")

        def walking_to_supply():
            now = resident(s, who)[1]
            return now if now.get("activity") == "Walking to the building materials" else None

        wait(walking_to_supply, 30, "Thea to walk to the building materials")
        s.command("testsite batch19_empty_yard", "Site ready.")
        print(f"  [{time.monotonic()-began:4.0f}s] Emptied supply chest while Thea walked to it", flush=True)

        def stopped_cleanly():
            now = resident(s, who)[1]
            prob = now.get("builderProblem") or ""
            act = now.get("activity") or ""
            if "still needs" in prob:
                return now
            if act != "Walking to the building materials" and prob:
                return now
            time.sleep(0.25)
            return None

        final = wait(stopped_cleanly, 60, "Thea to report missing materials from empty chest")
        prob = final.get("builderProblem") or ""
        assert "still needs" in prob, final
        print(f"  [{time.monotonic()-began:4.0f}s] Thea reported: {prob}", flush=True)

        log_path = s.out / "data/Logs/server-main.log"
        log_text = log_path.read_text("utf-8-sig", errors="replace")
        assert "still needs" in log_text, "Expected Notification with 'still needs' in server-main.log"
        assert "waits:" in log_text and "still needs" in log_text, "Expected clean 'waits:' Notification in server-main.log"
        assert "Building work stopped" not in log_text, "Unexpected 'Building work stopped' warning in server-main.log!"
        assert "Village Society Sim suspended" not in log_text, "Unexpected 'Village Society Sim suspended' warning in server-main.log!"
        print("PASS #535: emptied chest logged clean Notification with zero warnings", flush=True)

        s.healthy()
        s.stop()
    print(f"PASS batch19_empty_builder complete in {(time.monotonic()-began)/60:.2f} min", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

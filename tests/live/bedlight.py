"""A villager with a burning torch gives light, and lies in bed without any (#687). Needs the published editor (editor.py).

    python -B tests/live/bedlight.py "<folder with SocietySim.Cli.exe>"

The game of a player asks everybody around for their light in each picture. An error in that answer ends the game.
"""
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Session, wait


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 22", "")
        s.api("teleport", dict(x=512058, y=5, z=512026))
        for way, bed, light in (("lamp", False, True), ("lampinbed", True, False)):
            who = re.search(r"Lamp (\d+), in bed (True|False)", s.command("testsite " + way, "Lamp "))
            assert who[2] == str(bed), who[0]

            def seen():
                told = " ".join(r["text"] for r in s.api("command", {"text": f".testlamp {who[1]}", "wait_ms": 500})["replies"])
                return re.search(rf"Seen in bed {bed}, light (\d+)", told)
            shines = int(wait(seen, 30, "the player to see it")[1])
            assert (shines > 0) == light, shines
            time.sleep(5)  # Some hundred pictures.
            assert s.editor()["gameRunning"], s.editor()["status"]
            s.healthy()
            print(f"PASS {'in bed' if bed else 'beside the bed'} the burning torch gives a light of {shines}, and the game goes on", flush=True)
        s.stop()


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    main(Path(sys.argv[1]))

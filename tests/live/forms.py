"""What builders know about parts of a house fits what the game does with these blocks. Needs the published editor (editor.py).

    python tests/live/forms.py "<folder with SocietySim.Cli.exe>"
"""
import re
import sys
from pathlib import Path

from editor import ROOT, Session


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        text = s.command("testsite forms", "Forms ")
        print(text, flush=True)
        assert re.search(r"Bad 0:", text), text
        print("PASS every part goes into a chest as the game gives it back", flush=True)
        s.healthy()
        s.stop()


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    main(Path(sys.argv[1]))

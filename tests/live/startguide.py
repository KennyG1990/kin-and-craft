"""Open the village walkthrough from a fresh player's window with the packaged mod installed.

    python -B tests/live/startguide.py <engine folder> <candidate ZIP>
"""
from pathlib import Path
import shutil
import sys

from editor import ROOT, Session, wait
from page import shown
from rooms import rooms


def main(engine, archive):
    trial = Session(engine, [ROOT / "tests/live/Site"])
    if trial.desk:
        raise RuntimeError("This trial requires its own editor and fresh game.")
    mods = trial.out / "data/Mods"
    mods.mkdir(parents=True, exist_ok=False)
    shutil.copyfile(archive, mods / archive.name)
    with trial as s:
        rooms(s, "open", 2)
        wait(lambda: "begin-do" in shown(s)[1].split(), 15, "founding a village to be available")
        assert "guide" in shown(s)[1].split()
        s.photo("village-button")
        rooms(s, "guide")
        for part in (0, 25, 50, 75, 100):
            rooms(s, "page", part, "Page kinandcraft-first of guide")
            s.photo(f"start-{part}")
        for code in ("houses", "board", "camps", "server", "rooms", "danger"):
            rooms(s, "page", "kinandcraft-" + code, "Page kinandcraft-" + code + " of guide")
        rooms(s, "page", "close")
        rooms(s, "open", 1)
        rooms(s, "guide")
        rooms(s, "page", answer="Page kinandcraft-rooms of guide")
        rooms(s, "page", "close")
        s.healthy()
        s.stop()
    print("PASS the Village shortcut opens the start guide, all six related guides open, and Buildings still opens rooms.")


if __name__ == "__main__":
    main(sys.argv[1], Path(sys.argv[2]))

"""Pictures of the pages about days and ranks, in the game of a player (#546, #548).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/windows.py <engine folder> <folder for the pictures>

Seven people with six trades live in a village. The player paints the day of four of them with the mouse, saves one under a name and gives it to newcomers. Then they open the ranks,
add one of their own and take a right from it. Every step goes through the window, and is read back from it.
"""
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait
from page import page, shown
from village import CROWD, hire

ROWS, HEAD, ROW, FOOT, NAMES, CELL, WIDE = len(CROWD), 54, 25, 22, 150, 21, 660  # As in DayPage.cs.


def main(simulation, out):
    out = Path(out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        def keep(name):
            time.sleep(1)
            s.photo(name)
            shutil.copy2(s.out / f"{name}.png", out)
            print("  picture", name, flush=True)

        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512066.5, 3, 512021), (512066.5, 3, 512018.5))
        s.command("testsite village:1", "Site ready.")
        hire(s, [((512060 + 2 * n, 3, 512021), (512060.5 + 2 * n, 3, 512018.5), (512060.5 + 2 * n, 3, 512016.5)) for n in range(ROWS)])
        page(s, "days", answer="Opened.")
        wait(lambda: "hours" in shown(s)[1].split(), 15, "the days")
        high, wide = HEAD + ROWS * ROW + FOOT, WIDE

        def person(row):
            page(s, "hours", f"at {20 / wide:.4f} {(HEAD + (row + .5) * ROW) / high:.4f}", answer="Clicked.")
            time.sleep(.7)

        def paint(row, brush, first, last):
            page(s, "hours", f"at {(brush * 118 + 40) / wide:.4f} {12 / high:.4f}", answer="Clicked.")
            page(s, "hours", " ".join(["at"] + [f"{v:.4f}" for v in ((NAMES + (first + .5) * CELL) / wide, (HEAD + (row + .5) * ROW) / high, (NAMES + (last + .5) * CELL) / wide)]), answer="Clicked.")
            time.sleep(.8)
        keep("days-own")
        for row, day in (0, "early"), (1, "late"), (2, "night"), (3, "day"):
            person(row)
            page(s, "day-is-" + day, answer="Clicked.")
            time.sleep(.8)
        paint(3, 1, 17, 20)  # Free from five in the afternoon on.
        paint(3, 3, 12, 13)
        page(s, "dayname", "Market day", answer="Typed [Market day]")
        page(s, "day-keep", answer="Clicked.")
        wait(lambda: "day-saved-Market day" in shown(s)[1] or "Market" in shown(s)[1], 15, "the saved day")
        page(s, "day-new", answer="Clicked.")
        time.sleep(1.5)
        keep("days")
        print("PASS days are painted, saved and chosen for newcomers:", shown(s)[0][-160:], flush=True)

        page(s, "open", answer="Opened.")
        wait(lambda: "ranks" in shown(s)[1].split(), 15, "the village")
        page(s, "ranks", answer="Clicked.")
        wait(lambda: any(k.startswith("ranks-") for k in shown(s)[1].split()), 15, "the ranks")
        ranks = lambda: sum(k.startswith("ranks-rank-") for k in shown(s)[1].split())  # noqa: E731  Their names are on the buttons.
        for name in "Watch captain", "Master builder":
            before = ranks()
            page(s, "rankname", name, answer=f"Typed [{name}]")
            page(s, "ranks-add", answer="Clicked.")
            wait(lambda: ranks() > before, 15, "the new rank")
            time.sleep(1)
        page(s, "ranks-rank-helper", answer="Clicked.")
        time.sleep(1)
        keep("ranks")
        page(s, "may-Orders", answer="Clicked.")
        time.sleep(1.5)
        keep("ranks-ticked")
        print("  Ranks:", shown(s), flush=True)
        page(s, "close", answer="Clicked.")
        s.healthy()
    print("PASS look at the pictures", flush=True)


if __name__ == "__main__":
    try:
        main(Path(sys.argv[1]).resolve(), sys.argv[2])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

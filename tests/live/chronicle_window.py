"""#746. Use the original village shortcut and the actual tab widget."""
import sys
import time
from chronicle import book, check, close, open_village, settle
from editor import ROOT, Session


def exercise(s):
    book(s, people=-1)
    s.photo("no-access")
    close(s)
    s.command("gamemode creative", "")
    s.command("time set 12", "")
    s.command("time calendarspeedmul 0.1", "")
    settle(s, 0)
    open_village(s)
    check(s, "section", tab=0, fits=1)
    s.photo("people")
    for n in (1, 2, 3, 4, 5):
        check(s, f"section {n}")
        time.sleep(2 if n == 5 else .6)
        check(s, "section", tab=n, fits=1)
        if n != 5:
            s.photo(("people", "buildings", "village", "places", "mods")[n])
    check(s, tab=0, present=1)
    s.photo("chronicle")
    check(s, "kin")
    for n in range(2, 7):
        check(s, f"Number{n}", tab=n-1)
    check(s, "Number3")
    check(s, "click 515 369", tab=2)
    s.photo("census")
    check(s, "section 0")
    time.sleep(1)
    check(s, "section", tab=0, fits=1)
    s.photo("returned")
    check(s, "section 5")
    time.sleep(2)
    check(s, "inspect", previous=1, entered=0, fresh=0)
    close(s)
    open_village(s)
    check(s, "section", tab=0, fits=1)
    close(s)
    for _ in range(2):
        assert s.api("hotkey", {"code": "village-rooms"})["handled"]


if __name__ == "__main__":
    trial = Session(sys.argv[1], [ROOT / "Villagers", ROOT / "tests/live/Site", ROOT / "tests/live/ChronicleProbe"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Dedicated idle editor and disposable world only")
    with trial as session:
        exercise(session)
        session.stop()
    print("PASS", trial.world)

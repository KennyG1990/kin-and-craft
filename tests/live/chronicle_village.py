"""Exercise the six Chronicle chapters in a fresh VS Live world (#736).
python -B tests/live/chronicle_village.py run/local-01/engine

No direct state changes to the Chronicle. The separate chronicle.py --family
scenario covers natural births. chronicle_endurance.py uses a Survival camp.
"""
import sys
import time

from chronicle import book, check, close, lodging, settle
from editor import ROOT, Session, wait
from house import THEA, YARD, DOOR, plan
from timber import arrive, hire


def works(s):
    book(s, people=-1)
    close(s)
    s.command("gamemode creative", "")
    who = hire(s, "yard", THEA, "builder stay", "Building")
    book(s, present=1)
    check(s, "kin")
    check(s, "Number6", tab=5)
    seal = check(s, "inspect", previous=0, fresh=0)["seal"]
    close(s)
    x, y, z = DOOR
    s.choose((x, y-.45, z), (x+.5, y, z+3.5), "villagepact house", "The small house can stand here.")
    s.choose(YARD, (YARD[0]+2.5, 3, YARD[2]-3), "villagepact supply", "Selected supply")
    s.command(f"villagepact build {who[1]}", "Building the small house.")
    book(s)
    check(s, "Number5", tab=4)
    assert check(s, "inspect", projects=1, builds=0)["missing"] > 0
    s.photo("works")
    check(s, "click 196 341")
    s.aim((x+.5, 5, z-3.5), (x+7, 3, z+9))
    s.photo("outline")
    book(s)
    preview = check(s, "inspect")
    assert preview["blocks"] == preview["missing"] > 0
    check(s, "Number5")
    check(s, "click 196 341")
    s.command("gamemode survival", "")
    time.sleep(3)
    book(s)
    check(s, "Number5")
    check(s, "inspect", blocks=0)
    s.photo("shortage")
    close(s)
    s.command("gamemode creative", "")
    pia = settle(s, 2)
    settle(s, 3)
    book(s, present=3)
    check(s, "Number6", tab=5)
    assert check(s, "inspect", entered=2, previous=1, left=0)["fresh"] >= 2
    s.photo("news")
    close(s)
    book(s)
    check(s, "inspect", previous=3, entered=0, left=0, fresh=0)
    close(s)

    def finished():
        book(s)
        result = check(s, "inspect")
        if not result["builds"]:
            close(s)
            time.sleep(10)
            return False
        return result

    done = wait(finished, 540, "recorded completion after cleanup")
    assert done["builds"] == done["fresh"] == done["doors"] == 1 and done["missing"] == 0
    s.photo("record")
    check(s, "Number5")
    check(s, "click 196 341")
    s.aim((x+.5, 5.75, z+.5), (x+3, 3, z+11))
    s.photo("flag")
    book(s)
    check(s, "inspect", flags=1, blocks=0, fresh=0, seal=seal)
    check(s, "Number5")
    check(s, "click 196 341")
    bed = next(p[:3] for p in plan() if p[3] == "bed")
    # Select the bed first. An unassigned arrival can wander off while we aim.
    s.choose(bed, (bed[0]+.5, 3, bed[2]+2.5), "villagepact bed", "Selected bed")
    s.aim((x+.5, 4, z+2.5), (x+.5, 3, z+4.5))
    arne = arrive(s, "kinandcraft:resident-arne", x+.5, z+2.5)
    lodging(s, *arne, "builder")
    book(s, present=4)
    check(s, "inspect", homes=1, entered=1)
    check(s, "Number3")
    check(s, "click 515 369", tab=2)
    s.photo("households")
    close(s)
    return who, pia, seal


def remember(s, who, pia, seal):
    s.command("villagepact end " + pia[2], "Agreement ended")
    book(s, deaths=0)
    check(s, "inspect", left=1)
    close(s)
    target, = s.api("entities?code=" + THEA)["server"]
    assert who[0] == THEA and target["id"] == who[1]
    s.command(f"entity cmd e[id={int(who[1])},alive=true] kill", "Ok, entity killed")
    time.sleep(2)
    after = book(s, deaths=1)
    check(s, "inspect", left=1, builds=1)
    check(s, "Number4", tab=3)
    s.photo("memorial")
    check(s, "click 585 351", tab=1)
    close(s)
    s.editor("open", {"mod": str(s.mods / "Villagers")})
    s.stop()
    s.play()
    book(s, present=after["present"], deaths=1)
    check(s, "inspect", builds=1, seal=seal, entered=0, left=0, fresh=0, flags=0)
    check(s, "Number4")
    s.photo("reopened")
    close(s)


if __name__ == "__main__":
    trial = Session(sys.argv[1], [ROOT / "Villagers", ROOT / "tests/live/Site", ROOT / "tests/live/ChronicleProbe"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Dedicated idle editor and disposable world only")
    with trial as session:
        remember(session, *works(session))
        session.stop()
    print("PASS", trial.world)

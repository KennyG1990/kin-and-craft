"""Isolated VS Live test, a hired builder, a bed, 30 rooted reeds and no store."""
import hashlib
import shutil
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from editor import ROOT, Session, wait
from house import THEA
from timber import BED, STAND, TREE, arrive, join, resident


def supply(s, archive):
    assert not s.desk and not s.out.exists() and not s.save.parent.exists() and not s.mods.exists()
    folder = s.out / "data/Mods"
    folder.mkdir(parents=True)
    target = folder / archive.name
    shutil.copyfile(archive, target)
    assert target.read_bytes() == archive.read_bytes()
    return hashlib.sha256(target.read_bytes()).hexdigest()


def block(s, x, y, z):
    return s.api(f"block?x={x}&y={y}&z={z}")


def setup(s):
    assert s.api("status")["world"] == s.world and s.world.startswith("vs-live-test-")
    s.command("time set 12", "")
    s.command("time calendarspeedmul 0.1", "")
    s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), STAND)
    for dz, part in enumerate(("head", "feet")):
        s.command(f"testsite block:{BED[0]},3,{BED[2]+dz},bed-wood-{part}-south", "Was air")
    plants = [(512079 + x, 3, 512014 + z) for x in range(5) for z in range(6)]
    for x, y, z in plants:
        s.command(f"testsite block:{x},{y},{z},tallplant-coopersreed-land-normal-free", "Was air")
    who = arrive(s, THEA)
    s.command("villagepact found Trial", "Founded Trial.")
    s.command("villagepact newcomer off", "Nobody new")
    join(s, who, "builder stay", "Building", BED)
    s.command("gamemode survival", "Game mode Survival set.")
    assert s.api("player")["mode"] == "Survival"
    assert all("-normal-" in block(s, *p)["server"]["block"] for p in plants)
    s.command("villagepact home 1", "is thinking about a house for")
    return who, plants


def check(s, who, plants, log=print):
    log("Waiting for a cottage and a basket")
    ticket = None
    seen = None

    def progress():
        nonlocal ticket, seen
        _, data = resident(s, who)
        order = data.get("builderOrder", "")
        if order.startswith("a0782") and order[12:13] == "8":
            ticket = order
        status = tuple(data.get(k) for k in ("job", "activity", "lacking", "builderProblem"))
        if status != seen:
            log("Worker", *status)
            seen = status
        assert not data.get("basketPending")
        return data.get("firstBasket")

    tag = wait(progress, 420, "autonomous basket")
    assert ticket and "one room and a hearth" in (s.out / "data/Logs/client-chat.log").read_text("utf-8", "replace")
    assert sum("-harvested-" in block(s, *p)["server"]["block"] for p in plants) == 24
    verify(s, who, tag)
    log("PASS 24 cut, matching shared basket on both sides")
    return tag


def verify(s, who, tag):
    _, x, y, z, dimension = tag.split()
    assert dimension == "0"
    view = block(s, x, y, z)
    assert view["block"] == view["server"]["block"] == "game:stationarybasket-east"
    assert len(view["server"]["inventory"]["slots"]) == 8
    _, worker = resident(s, who)
    assert worker.get("firstBasket") == tag and not worker.get("basketPending")
    s.healthy()


if __name__ == "__main__":
    engine, zipfile = map(Path, sys.argv[1:])
    trial = Session(engine, [ROOT / "tests/live/Site"])
    print("Testing", supply(trial, zipfile))
    with trial:
        identity, crops = setup(trial)
        marker = check(trial, identity, crops)
        trial.stop()
        trial.play()
        time.sleep(2)
        verify(trial, identity, marker)
        print("PASS basket after reload")

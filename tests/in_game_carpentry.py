"""#51. Run after linen. Use a single boards order, stop for review on any mismatch."""
from in_game_trades import (h, world, nav, trades, guard, load, save, read, command, membership,
                            delivery, photo, roster, check_source, tool)
from in_game_spinning import materials, stock as textile_stock
import in_game_garden as garden
import hashlib
import os
from pathlib import Path
import re
import sys
import time

CHEST = (512064,4,512016)
STAND = (512066.5,4,512016.5)
TOOLS = [(0,"game:saw-copper",1),(1,"game:chisel-copper",1),(2,"game:hammer-copper",1)]
START = TOOLS+[(3,"game:log-placed-oak-ud",1)]
END = TOOLS+[(4,"game:plank-oak",12)]


def recipe():
    path = Path(os.environ["APPDATA"])/"Vintagestory/assets/survival/recipes/grid/plank.json"
    return hashlib.sha256(path.read_bytes()).hexdigest()


def stock():
    return delivery.counts(CHEST,"game:chest-south")


def condition(label, done):
    name,_ = nav.context()
    assert stock()==(END if done else START)
    view = tool("vs_get_block", **dict(zip("xyz",CHEST)),condition_world=name)
    trades.check_identity(view,"game:chest-south")
    slots = view["server"]["inventory"]["slots"]
    assert [{k:v for k,v in s.items() if k!="condition"} for s in slots]==view["inventory"]["slots"]
    save(label,view)
    assert slots[0]["condition"]==dict(nominal=250,remaining=249 if done else 250,explicitWear=done)
    assert slots[1]["condition"] is None
    assert slots[2]["condition"]==dict(nominal=500,remaining=500,explicitWear=False)
    print(label,slots[0]["condition"],stock())


def hire():
    assert guard() and check_source()==load("source36")
    assert not (h.OUT/"carpenter-ticket.json").exists()
    save("boards-rule",recipe())
    worker = read("nico")[0]
    delivery.aim(CHEST,STAND)
    condition("boards-stock",False)
    command("villagepact boards "+str(worker["id"]),"Need a nearby contracted carpenter",True)
    delivery.aim((512052,3.75,512034),(512050.5,4,512033.5))
    command("villagepact bed","Selected bed 512052,4,512034.")
    delivery.aim(CHEST,STAND)
    ticket = membership.offer("carpenter-ticket","carpentry","nico")
    command("villagepact review "+ticket,"Carpentry in exchange for lodging.")
    command("villagepact confirm "+ticket,"Joined Oak.")
    command("villagepact linen "+str(worker["id"]),"Need a nearby contracted weaver",True)


def order():
    assert guard() and check_source()==load("source36") and recipe()==load("boards-rule")
    assert not (h.OUT/"boards-initial.json").exists()
    worker = read("nico")[0]
    assert load("carpenter-ticket")["person"]==worker["watched"]["village:identity"]
    cmd = "villagepact boards "+str(worker["id"])
    wrong = (512061,4,512016)
    previous = delivery.counts(wrong,"game:chest-south")
    # The arborist stands on the south approach. Select from the west.
    delivery.aim(wrong,(512060.5,4,512016.5))
    command("villagepact supply","Selected supply at 512061, 4, 512016")
    command(cmd,"Need a copper saw",True)
    assert previous==delivery.counts(wrong,"game:chest-south")
    delivery.aim(CHEST,STAND)
    command("villagepact supply","Selected supply at 512064, 4, 512016")
    before = roster("boards-before")
    condition("boards-initial",False)
    command(cmd,"Oak boards requested.")
    start = time.monotonic()
    rows = []
    while time.monotonic()-start<40:
        current = read("nico")[0]
        status = current["watched"]
        assert current["id"]==worker["id"] and status["village:identity"]==before["Nico"]["village:identity"]
        row = [current["x"],current["y"],current["z"],status.get("village:activity"),
               status.get("village:decision"),status.get("village:result")]
        if not rows or rows[-1]!=row:
            rows.append(row)
            save("boards-execution",rows)
            print(row,flush=True)
        if status.get("village:job")=="blocked":
            raise RuntimeError(status["village:activity"])
        if status.get("village:result")=="saw completed":
            break
        time.sleep(.12)
    assert status.get("village:result")=="saw completed" and status["village:orders"]=="1"
    assert status["village:job"]=="done" and not status.get("village:unsettled")
    time.sleep(.6)
    condition("boards-final",True)
    after = roster("boards-after")
    assert all(after[k]==v for k,v in before.items() if k!="Nico")
    command(cmd,"Select the timber chest first",True)
    assert stock()==END and previous==delivery.counts(wrong,"game:chest-south")
    photo("boards51")
    print("PASS carpenter stored 12 boards and one saw wear")


def reopen(housed=False):
    assert stock()==END and recipe()==load("boards-rule") and textile_stock()==materials(5)
    garden.reopen(woven=True,sawn=True,housed=housed)
    assert textile_stock()==materials(5)
    save("persisted-linen",textile_stock())
    assert roster("weaver-reload")==load("boards-after-roster")
    condition("boards-restored",True)


if __name__=="__main__":
    assert re.fullmatch("trades36-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    {"hire":hire,"order":order,"reopen":reopen}[sys.argv[2]]()

"""After the populated trial, within its isolated session. Never issue a second live planting on failure."""
import sys
import time
from in_game_trades import (h, world, nav, trades, guard, load, save, read, command, membership,
                            delivery, photo, roster, check_source)
import re

CHEST = (512068,4,512006)
BED = (512066,4,512006)
STAND = (512067.5,4,512008.5)


def look(at):
    h.api("look",dict(zip("xyz",at)))
    time.sleep(.7)


def near():
    h.api("teleport",dict(zip("xyz",STAND)))
    time.sleep(.85)


def stock():
    return delivery.counts(CHEST,"game:chest-west")


def hire():
    guard()
    check_source()
    assert not (h.OUT/"garden-ticket.json").exists()
    resident = read("nell")[0]
    near()
    command("villagepact plant "+str(resident["id"]),"Need a nearby contracted gardener",True)
    assert stock() == [(0,"game:treeseed-oak",4),(1,"game:treeseed-birch",4)]
    trades.check_identity(nav.block(BED),"game:air")
    delivery.aim((512075,3.75,512019),(512075.5,4,512021.5))
    command("villagepact bed","Selected bed 75, 4, 19.")
    near()
    ticket = membership.offer("garden-ticket","garden","nell")
    command("villagepact review "+ticket,"Gardening in exchange for lodging.")
    command("villagepact confirm "+ticket,"Joined Oak.")
    command("village assign "+str(resident["id"]),"No current village agreement",True)


def plant():
    guard()
    assert load("garden-ticket")["person"] == read("nell")[0]["watched"]["village:identity"]
    near()
    who = str(read("nell")[0]["id"])
    order = "villagepact plant "+who
    look(CHEST)
    command("villagepact supply","Selected supply at 68, 4, 6.")
    look((512066,3.5,512007))
    command(order,"Need oak seeds",True)
    assert stock() == [(0,"game:treeseed-oak",4),(1,"game:treeseed-birch",4)]
    look((512066,3.5,512006))
    before = roster("plant-before")
    command(order,"Oak planting requested.")
    rows = []
    deadline = time.monotonic()+32
    while time.monotonic()<deadline:
        worker = read("nell")[0]
        w = worker["watched"]
        row = [worker["x"],worker["z"]]+[w.get("village:"+k,"") for k in
            ("job","activity","decision","unsettled","result")]
        if not rows or rows[-1] != row:
            print(row,flush=True)
            rows.append(row)
        if row[2]=="blocked" or row[-1]=="plant completed":
            break
        time.sleep(.15)
    save("garden-execution",rows)
    assert rows[-1][-1]=="plant completed" and rows[-1][2]=="done"
    time.sleep(1)
    after = roster("plant-after")
    assert all(after[name]==state for name,state in before.items() if name!="Nell")
    assert after["Nell"]["village:orders"] == "1"
    assert after["Nell"]["village:identity"] == before["Nell"]["village:identity"]
    command(order,"Select a nearby seed chest",True)
    verify("planted")
    photo("oak36")


def verify(label):
    nav.context()
    result = nav.block(BED)
    save(label+"-bed",result)
    trades.check_identity(result,"game:sapling-oak-free")
    assert result["blockEntity"]=="BlockEntitySapling"
    left = stock()
    save(label+"-stock",left)
    assert left == [(0,"game:treeseed-oak",3),(1,"game:treeseed-birch",4)]
    assert not h.api("viewport")["mouseGrabbed"]
    print("PASS",label,left,result["block"])


def reopen(woven=False,sawn=False,housed=False):
    import trade_equipment as eq
    guard()
    verify("before-save")
    before = roster("before-save")
    name,root = nav.context()
    pid = h.api("status")["process"]
    assert h.editor("stop",{})["stopped"] and h.editor("play",{})["started"]
    assert h.ready(name)["process"] != pid
    verify("reloaded")
    assert roster("reloaded")==before
    equipment = eq.plan(nav,trades)
    if woven:
        from in_game_spinning import CHEST, stock as textiles, materials
        assert textiles() == materials(5)
        # Slot 3 is the linen output. Check the exact slot above as well as
        # the item and its quantity in the full two-sided equipment survey.
        equipment = [(pos,code,floor,"@linen-normal-down:1" if pos==CHEST else contents)
                     for pos,code,floor,contents in equipment]
    if sawn:
        from in_game_carpentry import CHEST, END, stock as boards
        assert woven and boards()==END
        equipment = [(pos,code,floor,"saw-copper:1 chisel-copper:1 hammer-copper:1 plank-oak:12"
                      if pos==CHEST else contents) for pos,code,floor,contents in equipment]
    eq.verify("persisted36",equipment,nav,trades,save)
    assert delivery.counts(delivery.STORE,"game:chest-west")==[(0,"game:flour-spelt",2)]
    assert delivery.counts(delivery.SOURCE,"game:chest-east")==[(0,"game:grain-spelt",2)]
    assert not delivery.counts(delivery.MILL,"game:quern-granite")
    assert not housed or (woven and sawn)
    command("villagepact roster",f"population {2+int(woven)+int(sawn)+26*int(housed)} ")
    print("PASS roster and planting after deliberate reopen")


if __name__ == "__main__":
    assert re.fullmatch("trades36-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    {"hire":hire,"plant":plant,"reopen":reopen}[sys.argv[2]]()

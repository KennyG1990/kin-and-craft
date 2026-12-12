"""#55. Run in vs-live with the game lock, same offline engine home as in_game_mill."""
from in_game_mill import (prepare, nav, condition, world, delivery, command, tool, h, MOD,
                          membership, trades, save, load, sys, time)
from shift import photo
import re

BED = (512052,4,512005)
ABOVE = (512052,5,512005)
AIR, COVER = "game:air", "game:planks-oak-we"
BED_ALERT = "Orin: My bed at "
FULL = "Orin: I'm carrying flour."
BED_CLEAR = "Orin: I can use my bed"
STORED = "Orin: I delivered the flour."


def guard():
    delivery.guard()
    name, root = nav.context()
    assert name == load("fixture")["world"] and not h.api("failures")["failures"]
    def files(folder):
        return {p.relative_to(folder):p.read_bytes() for p in folder.rglob("*") if p.is_file()}
    assert files(MOD/"Villagers")==files(root/"Villagers")
    assert h.api("viewport")["captures"]==0
    return h.api("status")["process"]


def obstruction(cover):
    guard()
    trades.check_identity(nav.block(BED),"game:bed-wood-head-east")
    trades.check_identity(nav.block(ABOVE),AIR if cover else COVER)
    code = COVER if cover else AIR
    assert h.api("block",dict(zip("xyz",ABOVE),code=code))["placed"]==code
    time.sleep(.75)
    trades.check_identity(nav.block(ABOVE),code)


def messages(label, expected):
    guard()
    # Observe more than two bed checks, including the quiet periods.
    time.sleep(5)
    lines = tool("vs_chat",count=150)
    rows = [r for r in lines if r["text"].startswith("Orin: ")]
    save(label,rows)
    print(label,rows,flush=True)
    assert len(rows)==len(expected)
    for row, prefix in zip(rows,expected,strict=True):
        assert row["type"]=="Notification" and row["text"].startswith(prefix)
        if prefix in (BED_ALERT,FULL):
            assert ("at 71, 4, 19 " if prefix==FULL else "at 52, 4, 5 ") in row["text"]
            assert ("free a slot" if prefix==FULL else "clear the space") in row["text"]
        if prefix==BED_CLEAR:
            assert "at 52, 4, 5 " in row["text"]


def start():
    import plot_guard
    nav.layout()
    condition.start()
    name, pid, _, _ = prepare(plot_guard.check)
    print("Joined",name,pid)
    delivery.start("native55")


def block():
    pid = guard()
    messages("ordinary",[])
    obstruction(True)
    messages("covered",[BED_ALERT])
    photo("bed-alert")
    delivery.full_store("full55")
    messages("full",[BED_ALERT,FULL])
    photo("store-alert")
    assert guard()==pid


def reopen():
    pid = guard()
    messages("before-reopen",[BED_ALERT,FULL])
    state = delivery.audit("blocked55")
    assert delivery.cargo(state["worker"])==[("game:flour-spelt",1)]
    world.stop()
    assert world.play()!=pid
    assert guard()!=pid
    messages("after-reopen",[])
    trades.check_identity(nav.block(ABOVE),COVER)
    current = delivery.audit("restored55")
    assert delivery.cargo(current["worker"])==delivery.cargo(state["worker"])
    for key in ("orders","delivery","identity","result"):
        assert state["worker"]["watched"]["village:"+key]==current["worker"]["watched"]["village:"+key]
    assert current["stock"]==state["stock"] and current["output"]==state["output"]


def repair():
    pid = guard()
    obstruction(False)
    messages("uncovered",[BED_CLEAR])
    worker = delivery.guard()
    w = worker["watched"]
    assert w["village:job"]=="blocked" and w["village:result"]=="deposit declined"
    items = delivery.counts(delivery.SECOND,"game:chest-south")
    assert len(items)==16 and all(row[1:]==("game:stick",1) for row in items)
    delivery.aim(delivery.SECOND,(512072.5,4,512021.5))
    command("villagepact store","Selected store")
    prefix = "villagepact recover "+str(worker["id"])+" "
    command(prefix+"0"*32,"No matching interrupted order",True)
    command("testdoor space","One free slot")
    messages("space-only",[BED_CLEAR])
    assert delivery.cargo(delivery.guard())==[("game:flour-spelt",1)]
    command(prefix+w["village:delivery"],"Resuming")
    after = delivery.watch("completed55",seconds=18)
    messages("repaired",[BED_CLEAR,STORED])
    photo("resolved")
    assert not delivery.cargo(after["worker"]) and not after["quern"]
    for key in ("stock","output"):
        assert list(map(list,after[key]))==load("restored55")[key]
    done = after["worker"]["watched"]
    assert done["village:delivery"]==w["village:delivery"] and done["village:result"]=="deposit completed"
    assert int(done["village:orders"])==1+int(w["village:orders"])
    items = delivery.counts(delivery.SECOND,"game:chest-south")
    assert items[-1]==(15,"game:flour-spelt",1) and sum(n for _,c,n in items if c=="game:stick")==16
    command(prefix+w["village:delivery"],"No matching interrupted order",True)
    assert items==delivery.counts(delivery.SECOND,"game:chest-south")
    assert guard()==pid
    world.stop()
    assert world.play()!=pid
    messages("resolved-reopen",[])
    assert items==delivery.counts(delivery.SECOND,"game:chest-south")
    assert not delivery.cargo(delivery.guard())
    print("PASS owner alerts, quiet reopen, repairs and single deposit")


if __name__=="__main__":
    assert re.fullmatch("notices55-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    for step in sys.argv[2:]:
        {"start":start,"block":block,"reopen":reopen,"repair":repair}[step]()

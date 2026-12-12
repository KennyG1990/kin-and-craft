"""#44 after planting and before reopening. Only the initial linen request can start work."""
import hashlib
import os
from pathlib import Path
import re
import sys
import time
from in_game_trades import (h, world, nav, trades, guard, load, save, read, command, membership,
                            delivery, photo, roster, check_source)
import in_game_garden as garden

CHEST = (512057,4,512023)
STAND = (512060.5,4,512022.5)
LINEN = "game:linen-normal-down"
FIBER = "game:flaxfibers"
TWINE = "game:flaxtwine"


def materials(batch):
    if batch==5:
        return [(2,LINEN,1)]
    return ([(0,FIBER,16-4*batch)] if batch<4 else []) + ([(1,TWINE,batch)] if batch else [])


def stock():
    return delivery.counts(CHEST,"game:chest-east")


def recipes():
    base = Path(os.environ["APPDATA"])/"Vintagestory/assets/survival/recipes/grid"
    return {name:hashlib.sha256((base/name).read_bytes()).hexdigest() for name in ("twine.json","linen.json")}


def ready():
    assert guard() and check_source()==load("source36")
    assert stock()==materials(0)
    trades.check_identity(nav.block((512057,4,512022)),"game:table-normal")
    return read("elsa")[0]


def hire():
    elsa = ready()
    assert not (h.OUT/"weaver-ticket.json").exists()
    save("weaver-rules",recipes())
    delivery.aim(CHEST,STAND)
    command("villagepact linen "+str(elsa["id"]),"Need a nearby contracted weaver",True)
    delivery.aim((512059,3.75,512033),(512060.5,4,512031.5))
    command("villagepact bed","Selected bed 512059,4,512033.")
    delivery.aim(CHEST,STAND)
    ticket = membership.offer("weaver-ticket","weave","elsa")
    command("villagepact review "+ticket,"Weaving in exchange for lodging.")
    command("villagepact confirm "+ticket,"Joined Oak.")
    command("villagepact plant "+str(elsa["id"]),"Need a nearby contracted gardener",True)
    assert stock()==materials(0)


def linen():
    elsa = ready()
    assert load("weaver-ticket")["person"] == elsa["watched"]["village:identity"]
    assert not (h.OUT/"weaver-start.json").exists()
    assert recipes()==load("weaver-rules")
    before = roster("weaver-before")
    order = "villagepact linen "+str(elsa["id"])
    delivery.aim(CHEST,STAND)
    command("villagepact supply","Selected supply at 512057, 4, 512023")
    save("weaver-start",dict(worker=elsa,stock=stock()))
    command(order,"Plain linen requested.")
    start = time.monotonic()
    rows, seen = [], []
    while time.monotonic()-start<55:
        worker = read("elsa")[0]
        status = worker["watched"]
        assert worker["id"]==elsa["id"] and status["village:identity"]==before["Elsa"]["village:identity"]
        view = nav.block(CHEST)
        trades.check_identity(view,"game:chest-east")
        def contents(side):
            return [(i["index"],i["code"],i["count"]) for i in side["inventory"]["slots"] if i["count"]]
        client,server = contents(view),contents(view["server"])
        state = (status.get("village:activity"),status.get("village:result"),client,server)
        if not rows or rows[-1][-1]!=state:
            rows.append((round(time.monotonic()-start,2),worker["x"],worker["z"],state))
            print(rows[-1],flush=True)
            save("weaver-observed",rows)
        if client==server and (not seen or seen[-1]!=server):
            seen.append(server)
        if status.get("village:job")=="blocked":
            raise RuntimeError(status["village:activity"])
        if status.get("village:result")=="weave completed" and client==server==materials(5):
            break
        time.sleep(.1)
    assert seen==[materials(i) for i in range(6)],seen
    assert status.get("village:result")=="weave completed" and status["village:orders"]=="1"
    assert status["village:job"]=="done" and not status.get("village:unsettled")
    after = roster("weaver-after")
    assert all(after[k]==v for k,v in before.items() if k!="Elsa")
    command(order,"Select the flax chest first",True)
    assert stock()==materials(5)
    save("weaver-end",dict(stock=stock(),counts=seen))
    photo("linen44")
    print("PASS four twine batches then one linen with no intervention")


def reopen():
    assert stock()==materials(5) and recipes()==load("weaver-rules")
    garden.reopen(woven=True)
    assert stock()==materials(5)
    save("persisted-linen",stock())
    assert roster("weaver-reload")==load("weaver-after-roster")
    print("PASS linen persisted")


if __name__=="__main__":
    assert re.fullmatch("trades36-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    {"hire":hire,"linen":linen,"reopen":reopen}[sys.argv[2]]()

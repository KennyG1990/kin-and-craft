"""#58. From vs-live, isolated home, game lock held, fresh cancel58-* folder."""
from in_game_mill import (condition, nav, prepare, delivery, h, command, load, save, read, sys,
                          home, time, world)
from in_game_notices import guard
from cancel_replay import replay
import re


def prepare_world():
    nav.layout()
    condition.start()
    prepare()


def watch_pause(who,partial):
    deadline = time.monotonic()+45
    while time.monotonic()<deadline:
        w = read("orin")[0]["watched"]
        assert w["village:job"]=="mill",w.get("village:activity")
        if w.get("village:decision")=="grind" and (not partial or int(w.get("village:progress",0))>=3):
            command("village pause "+who,"Shift paused")
            return
        time.sleep(.035)
    raise TimeoutError("No grind observed")


def paused(label):
    state = delivery.audit(label)
    w = state["worker"]["watched"]
    assert w["village:paused"]=="True" and w["village:job"]=="mill" and not w["village:unsettled"]
    assert state["stock"]==[(0,"game:grain-spelt",3)] and not state["output"]
    assert state["quern"]==[(0,"game:grain-spelt",1)] and not delivery.cargo(state["worker"])
    assert not int(w.get("village:orders",0))
    return w


def interrupt():
    pid = guard()
    initial = delivery.audit("initial58")
    assert initial["stock"]==[(0,"game:grain-spelt",4)] and not initial["output"] and not initial["quern"]
    who = str(initial["worker"]["id"])
    delivery.select()
    command("villagepact deliver "+who,"Delivering one batch")
    watch_pause(who,False)
    time.sleep(1)
    w = paused("cancelled58")
    assert w["village:result"]=="grind cancelled" and int(w["village:progress"])==0
    ticket = load("employ34")
    import json
    journals = [p.with_suffix(".json") for p in (home/"actions").glob("*/*.after")
                if json.loads(p.with_suffix(".json").read_bytes())["Ticket"]==ticket["ticket"]]
    assert len(journals)==1
    row = replay(journals[0])
    assert row["request"]["orderId"]==w["village:delivery"] and row["Station"]=="0/512050/4/512009"
    assert ticket["person"]==w["village:identity"] and row["Energy"]==int(w["village:energy"])
    assert int(initial["worker"]["watched"]["village:energy"])==row["Energy"]
    assert guard()==pid
    save("witness58",row)
    print("PASS one untouched batch, one cancellation, no cost")


def partial():
    guard()
    who = str(delivery.guard()["id"])
    command("village resume "+who,"Shift resumed")
    watch_pause(who,True)
    first = paused("partial58")
    assert int(first["village:progress"])>=3 and first["village:decision"]=="grind"
    time.sleep(2)
    assert paused("frozen58")==first
    print("PASS partial work held",first["village:progress"])


def finish():
    pid = guard()
    who = str(delivery.guard()["id"])
    before = load("witness58")
    command("village resume "+who,"Shift resumed")
    state = delivery.watch("final58")
    worker = state["worker"]
    w = worker["watched"]
    assert w["village:result"]=="deposit completed" and w["village:delivery"]==before["request"]["orderId"]
    assert int(w["village:orders"])==1 and int(w["village:energy"])==before["Energy"]-8
    assert state["stock"]==[(0,"game:grain-spelt",3)] and state["output"]==[(0,"game:flour-spelt",1)]
    assert not state["quern"] and not delivery.cargo(worker)
    assert guard()==pid
    folder = home/"actions"/before["world"]
    assert len(list(folder.glob(before["context"]+"-*.after")))==1
    print("PASS one charge and one delivered flour on original order")


def reopen():
    pid = guard()
    before = load("final58-outcome")
    world.stop()
    assert world.play()!=pid and guard()!=pid
    after = delivery.audit("reopened58")
    for key in ("stock","output","quern"):
        assert list(map(list,after[key]))==before[key]
    assert not delivery.cargo(after["worker"])
    for key in ("energy","identity","result","orders","delivery","job"):
        assert after["worker"]["watched"]["village:"+key]==before["worker"]["watched"]["village:"+key]
    print("PASS one delivery retained after reopening")


if __name__=="__main__":
    assert re.fullmatch("cancel58-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    for step in sys.argv[2:]:
        {"start":prepare_world,"interrupt":interrupt,"partial":partial,"finish":finish,"reopen":reopen}[step]()

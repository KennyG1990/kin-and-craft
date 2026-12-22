"""#71. Run in vs-live with both locks. Fresh isolated day71-... workspace only."""
import re
import sys
import time

import in_game_day as day
from in_game_day import command, guard, h, load, nav, save, world
import doors
from player_recovery import join
from in_game_withdrawal import receipt
from server_events import PassageWatch


def start():
    day.start()
    day.fixture()
    day.hire()
    day.stock()


def workshop():
    guard()
    command("time calendarspeedmul 0.01","")
    x,y,z=load("layout")["rows"][0]["q"]
    x+=3
    at=(x,y,z+4)
    assert not (h.OUT/"hall.json").exists()
    walls=[(x+i,y+k,z+j) for i in range(-5,6) for j in range(-2,5)
           if abs(i)==5 or j in (-2,4) if (i,j)!=(0,4) for k in range(2)]
    for p in walls:
        block=nav.block(p)
        assert block["block"]==block["server"]["block"]=="game:air"
    for p in walls:
        h.api("block",dict(zip("xyz",p),code="game:planks-oak-we"))
    time.sleep(.5)
    for p in walls:
        block=nav.block(p)
        assert block["block"]==block["server"]["block"]=="game:planks-oak-we"
    # Reuse only the isolated placement and inspection operations from #273.
    head,rest=doors.FIXTURE.split('        if (op=="survey"',1)
    marker="        var at = new BlockPos(512048,4,512010,0);"
    source=head.replace("@EQUIP@","")+f"        var at = new BlockPos({x},{y},{z+4},0);"+rest.split(marker,1)[1]
    result=join("Threshold",source)
    assert result["joined"] and not result["engineRelaunched"]
    day.aim(at,.25)
    command("testdoor place","Door closed")
    time.sleep(.6)
    door=nav.block(at)
    assert door["block"]==door["server"]["block"]=="game:door-solid-oak"
    save("hall",dict(at=at,door=door,walls=walls))
    h.api("teleport",load("layout")["player"])
    time.sleep(.7)
    guard()


def baseline():
    day.launch()
    trace=[]
    limit=time.monotonic()+52
    while time.monotonic()<limit:
        pair=day.observe()
        trace.append(pair)
        if any("No route" in a["activity"] for a in pair):
            break
        time.sleep(.35)
    save("baseline",trace)
    command("time calendarspeedmul 0.01","")
    command("testdoor inspect","Door closed")
    print("Observed activities",sorted({r["activity"] for pair in trace for r in pair}))
    print("Last",trace[-1])
    guard()
    assert any("No route" in r["activity"] for pair in trace for r in pair)
    assert all(r["orders"]=="0" and r["stock"]==[("game:grain-spelt",2),(None,0)] for r in trace[-1])


def sample(at,rows):
    people=h.api("entities?code=villagersample:resident-orin")["server"]
    seen=[]
    for row in rows:
        p=next(p for p in people if p["id"]==row["id"] and p["alive"])
        a=p["watched"]
        seen.append(dict(id=p["id"],x=round(p["x"],3),z=round(p["z"],3),
                         activity=a["village:activity"],orders=a.get("village:orders","0"),
                         energy=a.get("village:energy","0")))
    data=nav.block(at)["server"]["blockEntityData"]
    return dict(workers=seen,opened=data["opened"]=="True")


def crossings(label,trace,originally_open=False):
    """Compare a retained editor interval with sampled positions, even after Stop."""
    x,y,z=load("hall")["at"]
    record=load("events-"+("evening" if label=="outbound" else label))
    session=load("initial" if label=="outbound" else label+"-session")
    assert record["world"]==session["world"]==load("fixture")["world"]
    assert record["process"]==session["process"] and record["end"]>record["start"]
    log=record["events"]
    assert log and len(log)%2==0,log
    assert all(e["door"]==[x,y,z] for e in log)
    assert len({e["token"] for e in log})==len(log)//2
    for enter,exit_ in zip(log[::2],log[1::2]):
        assert enter["token"]==exit_["token"] and enter["phase"]=="entry" and exit_["phase"]=="exit"
        assert enter["opened"] and enter["initiallyOpen"]==exit_["opened"]==exit_["initiallyOpen"]==originally_open
        assert int(enter["actor"][0])==int(exit_["actor"][0])==x
        assert {int(enter["actor"][2]),int(exit_["actor"][2])}=={z-1,z+1}
    assert any(r["opened"] for r in trace)
    seen={p["id"] for row in trace for p in row["workers"] if int(p["x"])==x and int(p["z"])==z}
    ids=[p["id"] for p in load("layout")["rows"]]
    if label=="outbound":
        assert len(log)==12
        assert seen==set(ids)
        assert any(p["activity"]=="Waiting for the workshop door" for row in trace for p in row["workers"])
    else:
        assert len(log)==2
        assert seen=={ids[1]}
    print("PASS",len(log)//2,"paired crossings",seen)


def begin(label):
    assert not (h.OUT/("events-"+label+".json")).exists()
    status=h.api("status")
    if label=="evening":
        assert status["process"]==load("initial")["process"]
    else:
        save(label+"-session",dict(world=status["world"],process=status["process"]))
    return PassageWatch()


def changed():
    """A player opens the surveyed door while the first resident approaches."""
    guard()
    at=load("hall")["at"]
    rows=load("layout")["rows"]
    x,y,z=at
    # Stand inside, within reach of the door and both querns for daystart.
    h.api("teleport",dict(x=x+.5,y=y,z=z-2.5))
    time.sleep(.7)
    existing=set((day.home/"days").glob("*/latest.json"))
    ids=" ".join(str(row["id"]) for row in rows)
    trace=[]
    opened=False
    watch=begin("changed")
    result=h.api("command",dict(text="/villagepact daystart "+ids,wait_ms=250))
    print(result)
    assert any("Opening shared day." in r["text"] for r in result["replies"]),result
    limit=time.monotonic()+28
    try:
        while time.monotonic()<limit:
            row=sample(at,rows)
            a,b=row["workers"]
            if not trace or [p["activity"] for p in trace[-1]["workers"]]!=[a["activity"],b["activity"]]:
                print("changed",a["activity"],b["activity"],row["opened"],flush=True)
            trace.append(row)
            assert a["z"]<z,row
            if not opened:
                assert not row["opened"],row
            if not opened and a["activity"]=="Approaching the door":
                assert b["activity"]=="Waiting for the workshop door"
                # Read the transient refusal before the next decision replaces it.
                print(h.api("command",dict(text="/testdoor open",wait_ms=35)))
                opened=True
            elif opened and b["z"]>z+1 and b["activity"] in ("Reached destination","Between commitments"):
                break
            time.sleep(.015 if opened else .07)
        else:
            raise AssertionError("Second resident did not finish walking")
    finally:
        save("changed-trace",trace)
    watch.finish("changed")
    checkpoint,=set((day.home/"days").glob("*/latest.json"))-existing
    save("timeline",checkpoint.parent.name)
    command("testdoor inspect","Door open")
    first_open=next(i for i,r in enumerate(trace) if r["opened"])
    assert all(r["opened"] for r in trace[first_open:])
    guard()
    pair=day.observe()
    save("changed-residents",h.api("entities?code=villagersample:resident-orin"))
    mark,actors=day.read_checkpoint(load("timeline"),"changed")
    save("changed",dict(mark=mark,actors=actors,residents=pair))
    print(pair)
    assert any(r["workers"][0]["activity"]=="Door unavailable, changed or restricted" for r in trace)
    assert all(r["orders"]=="0" and r["stock"]==[("game:grain-spelt",2),(None,0)] for r in pair)
    for row in rows:
        q=nav.block(row["q"])
        assert q["inventory"]==q["server"]["inventory"]
    crossings("changed",trace,True)


def settled(label):
    guard()
    command("villagepact daystatus","Active agreements 1.")
    command("testdoor inspect","Door closed")
    pair=day.observe()
    people=h.api("entities?code=villagersample:resident-orin")
    save(label+"-residents",people)
    mark,actors=day.read_checkpoint(load("timeline"),label)
    save(label,dict(mark=mark,actors=actors,residents=pair))
    z=load("hall")["at"][2]
    a,b=pair
    assert a["pos"][2]>z+1 and b["pos"][2]<z
    assert a["activity"]=="Agreement ended" and a["orders"]=="1" and a["energy"]=="100"
    assert b["orders"]=="2" and b["energy"]=="92"
    assert a["stock"]==[("game:grain-spelt",1),("game:flour-spelt",1)]
    assert b["stock"]==[(None,0),("game:flour-spelt",2)]
    for i,(resident,actor,row) in enumerate(zip(pair,actors,load("layout")["rows"],strict=True)):
        assert resident["rests"]=="1" and int(resident["occupant"])==0
        attrs=[next(p["watched"] for p in people[side] if p["id"]==resident["person"])
               for side in ("server","client")]
        assert attrs[0]==attrs[1]
        q=nav.block(row["q"])
        assert q["inventory"]==q["server"]["inventory"]
        assert all(g["rule"]["active"]==bool(i) for g in actor["goals"])
        done=sorted(g["fulfilled"] for g in actor["goals"] if "fulfilled" in g)
        assert done==([4,24] if not i else [12,32,68]),done
    print("PASS",label,mark,pair)
    return mark


def reopen():
    previous=settled("before-reload")
    pid=h.api("status")["process"]
    world.stop()
    assert world.play()!=pid
    time.sleep(2)
    after=settled("after-reload")
    assert after["Context"]==previous["Context"] and after["Contract"]==previous["Contract"]


def follow(morning=False):
    guard()
    at=load("hall")["at"]
    rows=load("layout")["rows"]
    trace=[]
    withdrawn=False
    label="return-trip" if morning else "outbound"
    interval=label if morning else "evening"
    watch=begin(interval)
    if morning:
        day.inspect("before-return",True)
        command("time calendarspeedmul 6","")
    else:
        day.launch()
    limit=time.monotonic()+155
    try:
        while time.monotonic()<limit:
            record=sample(at,rows)
            a,b=record["workers"]
            if not trace or trace[-1]!=record:
                if not trace or [r["activity"] for r in trace[-1]["workers"]]!=[a["activity"],b["activity"]]:
                    print(label,a["activity"],b["activity"],record["opened"],flush=True)
                trace.append(record)
            assert sum(int(r["x"])==at[0] and int(r["z"])==at[2] for r in (a,b))<=1,record
            assert not any(any(s in p["activity"].lower() for s in
                ("unavailable","suspended","no route","could not","unconfirmed","unable","occupied")) for p in (a,b)),record
            if morning and not withdrawn and a["activity"]=="Approaching the door":
                assert a["z"]>at[2]+1 and not record["opened"]
                command("villagepact end "+receipt(),"Rights withdrawn.")
                withdrawn=True
            if morning and withdrawn:
                assert a["orders"]=="1" and a["z"]>at[2]+1
            if (morning and withdrawn and b["orders"]=="2" and b["energy"]=="92" or
                not morning and all(r["activity"]=="Sleeping" for r in (a,b))):
                break
            time.sleep(.12)
        else:
            raise AssertionError("No completed journey")
    finally:
        save(label,trace)
        command("time calendarspeedmul 0.01","")
    command("testdoor inspect","Door closed")
    guard()
    watch.finish(interval)
    crossings(label,trace)
    if not morning:
        day.inspect("sleep",True)
        day.audit(load("timeline"),"sleep",True)
    else:
        command("villagepact end "+receipt(),"No active agreement",True)
        settled("products")


if __name__=="__main__":
    assert __debug__ and re.fullmatch("day71-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    for step in sys.argv[2:]:
        {"start":start,"workshop":workshop,"baseline":baseline,"evening":follow,"changed":changed,
         "morning":lambda:follow(True),"night":lambda:day.reload("overnight",True),
         "audit":lambda:crossings("outbound",load("outbound")),"reopen":reopen}[step]()

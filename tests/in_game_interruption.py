"""#75. Start with the shared entrance fixture, then run baseline or interrupt."""
import hashlib
import json
import math
import re
import sys
import time

import in_game_entrance as door
from in_game_entrance import day, guard, h, load, nav, receipt, save, world


def location(at):
    player=h.api("player")
    return ", ".join(str(v-int(player["pos"][k])+player["shown"][k]) for k,v in zip("xyz",at))


def alerts(label):
    rows=[r["text"] for r in day.tool("vs_chat",count=100)
          if r["type"]=="Notification" and "can't get through the door" in r["text"]]
    print(label,rows)
    save(label+"-alerts",rows)
    return rows


def verify_stop(label):
    snapshot=load(label)
    first,peer=snapshot["actors"]
    row=load("layout")["rows"][0]
    entry,=load("events-interrupt")["events"]
    at=load("hall")["at"]
    assert entry["phase"]=="entry" and entry["door"]==at and entry["opened"]
    assert list(map(math.floor,snapshot["residents"][0]["pos"]))==at

    def digest(value):
        return hashlib.sha256(value.encode()).hexdigest().upper()[:24]

    def site(pos):
        return digest(json.dumps(dict(zip("XYZ",pos),Dimension=0),separators=(",",":")))

    stop=first["lastStop"]
    assert stop["actorId"]==first["profile"]["actorId"] and stop["world"]==load("timeline")
    assert stop["token"]==entry["token"] and stop["eventId"]=="stop/"+entry["token"]
    assert stop["reason"]=="accessEnded" and stop["tick"]==0 and stop["mapRevision"]==3
    assert stop["origin"]==site(row["q"]) and stop["destination"]==site(row["bed"])
    assert stop["siteId"]==first["place"]=="door/"+digest(receipt())+"/"+site(at)
    assert "step" not in first and "lastStop" not in peer
    if label!="stopped":
        assert stop==load("stopped")["actors"][0]["lastStop"]
    print("PASS",label,"same physical and simulated doorway",at)


def inspect(label):
    guard()
    day.command("villagepact daystatus","Active agreements 1.")
    day.command("testdoor inspect","Door open")
    pair=day.observe()
    people=h.api("entities?code=villagersample:resident-orin")
    save(label+"-residents",people)
    mark,actors=day.read_checkpoint(load("timeline"),label)
    save(label,dict(mark=mark,actors=actors,residents=pair))
    print(label,mark["Batch"],pair)
    assert pair[0]["activity"]=="Agreement ended"
    for i,(info,row,actor) in enumerate(zip(pair,load("layout")["rows"],actors,strict=True)):
        s,c=[next(p for p in people[side] if p["id"]==row["id"]) for side in ("server","client")]
        assert s["watched"]==c["watched"]
        assert math.dist([s[k] for k in "xyz"],[c[k] for k in "xyz"])<.5
        q=nav.block(row["q"])
        assert q["inventory"]==q["server"]["inventory"]
        assert info["stock"]==[("game:grain-spelt",2),(None,0)] and info["orders"]=="0"
        assert actor["goals"] and all(g["rule"]["active"]==bool(i) for g in actor["goals"])
        assert not any("fulfilled" in g for g in actor["goals"])
    return mark


def interrupt(baseline):
    guard()
    rows=load("layout")["rows"]
    at=load("hall")["at"]
    x,y,z=at
    ticket=receipt()
    existing=set((day.home/"days").glob("*/latest.json"))
    watch=door.begin("interrupt")
    trace=[]
    result=h.api("command",dict(text="/villagepact daystart "+" ".join(str(r["id"]) for r in rows),wait_ms=250))
    assert any("Opening shared day." in r["text"] for r in result["replies"]),result
    limit=time.monotonic()+24
    ended=None
    try:
        while time.monotonic()<limit:
            row=door.sample(at,rows)
            a,b=row["workers"]
            if not trace or [w["activity"] for w in trace[-1]["workers"]]!=[a["activity"],b["activity"]]:
                print(row,flush=True)
            trace.append(row)
            if ended is None and row["opened"] and int(a["x"])==x and z<=a["z"]<z+.6:
                assert b["activity"]=="Waiting for the workshop door"
                reply=h.api("command",dict(text="/villagepact end "+ticket,wait_ms=300))
                lines=[m["text"] for m in reply["replies"]]
                print(lines,flush=True)
                save("end-reply",lines)
                assert any("Rights withdrawn." in s for s in lines)
                ended=len(trace)
                limit=time.monotonic()+7
            time.sleep(.035 if ended else .01)
    finally:
        save("interrupt-trace",trace)
    events=watch.finish("interrupt")
    print("events",events)
    checkpoint,=set((day.home/"days").glob("*/latest.json"))-existing
    save("timeline",checkpoint.parent.name)
    assert ended
    after=trace[ended:]
    distance=min(math.hypot(a["x"]-b["x"],a["z"]-b["z"]) for a,b in (r["workers"] for r in after))
    print("Minimum distance",distance)
    inspect("stopped")
    day.command("villagepact end "+ticket,"No active agreement",True)
    if baseline:
        assert lines==["Agreement ended. Rights withdrawn."]
        return
    assert all(r["opened"] for r in after)
    verify_stop("stopped")
    assert len(events)==1 and events[0]["phase"]=="entry" and events[0]["door"]==at
    assert all(int(r["workers"][0]["z"])==z for r in after)
    assert len(lines)==1 and "door" in lines[0].lower() and "open" in lines[0].lower()
    assert "at "+location(at)+" is open and occupied." in lines[0]
    assert distance>1.5
    assert any(r["workers"][1]["activity"]=="Doorway occupied" for r in after)
    notices=alerts("stopped")
    assert len(notices)==1 and location(at) in notices[0]
    print("PASS interrupted crossing")


def reopen():
    guard()
    pid=h.api("status")["process"]
    before=load("stopped")["mark"]
    world.stop()
    assert world.play()!=pid
    watch=door.begin("reopened")
    time.sleep(6)
    after=inspect("reopened")
    verify_stop("reopened")
    assert before==after
    assert watch.finish("reopened")==[]
    assert not alerts("reopened")
    print("PASS unchanged snapshot, no repeat or door interaction")


def settle():
    """Let the engine request the pending travel results at their due tick."""
    guard()
    before=load("reopened")
    mark=day.home/"days"/load("timeline")/"latest.json"
    assert json.loads(mark.read_bytes())==before["mark"]
    actors=before["actors"]
    assert "step" not in actors[0] and actors[1]["step"]["dueTick"]==1
    watch=door.begin("settle")
    try:
        day.command("time calendarspeedmul 2","")
        h.wait(lambda:json.loads(mark.read_bytes())["Tick"]>=1,20)
    finally:
        day.command("time calendarspeedmul 0.01","")
    time.sleep(1)
    settled=inspect("settled")
    assert settled["Tick"]==1 and settled["Context"]==before["mark"]["Context"]
    current=load("settled")["actors"]
    verify_stop("settled")
    old,new=actors[1],current[1]
    assert old["place"]==new["place"]!=old["step"]["destination"]
    assert old["step"]["token"]!=new.get("step",{}).get("token")
    assert new["lastResult"]["kind"]=="blocked" and new["lastResult"]["step"]["token"]==old["step"]["token"]
    assert watch.finish("settle")==[]
    print("PASS neither trip was credited",settled["Batch"])


def loss():
    """Remove one disposable fixture resident during travel. No dismissal or stop receipt."""
    name=guard()
    assert re.fullmatch("vs-live-test-[0-9a-f]{10}",name)
    assert re.fullmatch("day71-interrupt86loss[a-z0-9]+",h.OUT.name)
    assert day.home.name=="stop86"+h.OUT.name.split("interrupt86")[1]
    assert not (h.OUT/"timeline.json").exists() and not (day.home/"days").exists()
    first,second=load("layout")["rows"]
    code="villagersample:resident-orin"
    original=h.api("entities?code="+code)
    save("loss-residents",original)
    for side in ("server","client"):
        assert sorted(p["id"] for p in original[side] if p["alive"])==sorted([first["id"],second["id"]])
    who=next(p for p in original["server"] if p["id"]==first["id"])
    day.command(f'villagepact daystart {first["id"]} {second["id"]}',"Opening shared day.")
    h.wait(lambda:list((day.home/"days").glob("*/latest.json")),20)
    checkpoint,=(day.home/"days").glob("*/latest.json")
    save("timeline",checkpoint.parent.name)
    at=load("hall")["at"]
    deadline=time.monotonic()+20
    while time.monotonic()<deadline:
        row=door.sample(at,[first,second])
        a,b=row["workers"]
        if row["opened"] and a["activity"]=="Crossing the doorway":
            assert b["activity"]=="Waiting for the workshop door"
            now=h.api("status")
            assert now["process"]==load("initial")["process"] and now["world"]==name
            p=next(p for p in h.api("entities?code="+code)["server"] if p["id"]==who["id"])
            assert p["alive"] and p["code"]==code and p["watched"]["village:identity"]==who["watched"]["village:identity"]
            assert p["watched"]["village:activity"]=="Crossing the doorway"
            before=checkpoint.read_bytes()
            removed=h.api("entity/remove",dict(id=p["id"]))
            save("loss",dict(removed=removed,observed=row))
            assert removed==dict(removed=p["id"],code=code)
            break
        time.sleep(.03)
    else:
        raise AssertionError("No crossing to challenge")
    time.sleep(3)
    day.command("villagepact daystatus","Day suspended. Review the paired save.")
    assert checkpoint.read_bytes()==before
    mark,actors=day.read_checkpoint(load("timeline"),"loss")
    assert all("step" in a and "lastStop" not in a and "retiredAt" not in a for a in actors)
    save("loss-pending",dict(mark=mark,actors=actors))
    for r in (first,second):
        q=nav.block(r["q"])
        assert q["inventory"]==q["server"]["inventory"]
        assert [(i["code"],i["count"]) for i in q["inventory"]["slots"]]==[("game:grain-spelt",2),(None,0)]
    guard()
    print("PASS missing traveller suspended the day with both trips pending and all grain intact")


def clear():
    """Control. The player steps out before the waiting interval expires."""
    guard()
    rows=load("layout")["rows"]
    at=load("hall")["at"]
    x,y,z=at
    h.api("teleport",dict(x=x+.5,y=y,z=z-2.5))
    time.sleep(.7)
    day.command("testdoor open","Door open")
    h.api("teleport",dict(x=x+.5,y=y,z=z+.32))
    time.sleep(.8)
    existing=set((day.home/"days").glob("*/latest.json"))
    watch=door.begin("clear")
    trace=[]
    reply=h.api("command",dict(text="/villagepact daystart "+" ".join(str(r["id"]) for r in rows),wait_ms=250))
    assert any("Opening shared day." in r["text"] for r in reply["replies"]),reply
    moved=False
    limit=time.monotonic()+26
    try:
        while time.monotonic()<limit:
            row=door.sample(at,rows)
            a,b=row["workers"]
            if not trace or [w["activity"] for w in trace[-1]["workers"]]!=[a["activity"],b["activity"]]:
                print(a["activity"],b["activity"],flush=True)
            trace.append(row)
            assert row["opened"] and all(p["activity"]!="Doorway occupied" for p in (a,b))
            if not moved and a["activity"]=="Waiting for a clear doorway":
                assert b["activity"]=="Waiting for the workshop door"
                time.sleep(.65)
                assert door.sample(at,rows)["workers"]==row["workers"]
                h.api("teleport",load("layout")["player"])
                moved=True
            if moved and all(p["z"]>z+1 and p["activity"]=="Reached destination" for p in (a,b)):
                break
            time.sleep(.07)
        else:
            raise AssertionError("Both residents should pass after clearance")
    finally:
        save("clear-trace",trace)
    events=watch.finish("clear")
    assert [r["phase"] for r in events]==["entry","exit","entry","exit"]
    assert events[0]["token"]!=events[2]["token"]
    for enter,leave in zip(events[::2],events[1::2]):
        assert enter["token"]==leave["token"] and enter["actor"][2]<z and leave["actor"][2]>z+1
    assert all(e["door"]==at and e["initiallyOpen"] and e["opened"] for e in events)
    assert not alerts("clear")
    checkpoint,=set((day.home/"days").glob("*/latest.json"))-existing
    save("timeline",checkpoint.parent.name)
    day.command("testdoor inspect","Door open")
    day.command("villagepact daystatus","Active agreements 2.")
    pair=day.observe()
    save("clear-residents",h.api("entities?code=villagersample:resident-orin"))
    mark,actors=day.read_checkpoint(load("timeline"),"clear")
    save("clear",dict(mark=mark,actors=actors,residents=pair))
    assert all(r["orders"]=="0" and r["stock"]==[("game:grain-spelt",2),(None,0)] for r in pair)
    for row in rows:
        q=nav.block(row["q"])
        assert q["inventory"]==q["server"]["inventory"]
    guard()
    print("PASS both crossed after player cleared the door",pair)


def work():
    """Close the clear door between trips, then let the normal shift run."""
    guard()
    x,y,z=load("hall")["at"]
    assert all(p["pos"][2]>z+1 for p in day.observe())
    h.api("teleport",dict(x=x+.5,y=y,z=z-2.5))
    time.sleep(.8)
    day.command("testdoor close","Door closed")
    h.api("teleport",load("layout")["player"])
    time.sleep(.8)
    watch=door.begin("work")
    try:
        day.command("time calendarspeedmul 5","")
        day.wait_cycle("work-trace",True)
    finally:
        day.command("time calendarspeedmul 0.01","")
    events=watch.finish("work")
    assert len(events)==8 and len({r["token"] for r in events})==4
    for enter,leave in zip(events[::2],events[1::2]):
        assert enter["phase"]=="entry" and leave["phase"]=="exit" and enter["token"]==leave["token"]
        assert enter["opened"] and not leave["opened"]
        assert {int(enter["actor"][2]),int(leave["actor"][2])}=={z-1,z+1}
    assert all(e["door"]==[x,y,z] and not e["initiallyOpen"] for e in events)
    day.command("testdoor inspect","Door closed")
    assert not alerts("work")
    day.inspect("sleep",True)
    day.audit(load("timeline"),"sleep",True)
    print("PASS two millers worked and slept after clearance")


if __name__=="__main__":
    assert __debug__ and re.fullmatch("day71-interrupt[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    for step in sys.argv[2:]:
        {"baseline":lambda:interrupt(True),"interrupt":lambda:interrupt(False),"reopen":reopen,
         "settle":settle,"clear":clear,"work":work,"loss":loss}[step]()

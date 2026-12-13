"""#63. From vs-live, fresh scratch home and both locks.
A: in_game_day.py day56-63a start fixture hire stock launch evening
then this script day56-63a release reload reload finish returned.
B: this script day56-63b short finish returned.
"""
import re
import sys
import time

import in_game_day as day
from in_game_day import command, h, load, save, world


def receipt():
    first=load("layout")["rows"][0]
    reply=load("offer-"+str(first["id"]))["replies"][0]["text"]
    return re.fullmatch(r"Considering ([a-f0-9]{32})\. Review before confirming\.",reply)[1]


def release():
    day.inspect("before-release",True)
    command("time calendarspeedmul 0.01","")
    command("villagepact end "+receipt(),"Rights withdrawn.")
    time.sleep(1)
    command("villagepact end "+receipt(),"No active agreement",True)
    verify("after-release",True)


def verify(label,sleep):
    day.guard()
    command("villagepact daystatus","Active agreements 1.")
    command("villagepact roster","population 1")
    pair=day.observe()
    a,b=pair
    people=h.api("entities?code=villagersample:resident-orin")
    save(label+"-residents",people)
    mark,actors=day.read_checkpoint(load("timeline"),label)
    save(label,dict(mark=mark,actors=actors,residents=pair))
    assert a["activity"]=="Agreement ended" and int(a["occupant"])==0 and a["rests"]=="0"
    assert a["energy"]=="82" and a["orders"]=="1"
    assert int(b["occupant"])==(b["person"] if sleep else 0)
    assert b["rests"]==("0" if sleep else "1") and b["energy"]==("82" if sleep else "92")
    assert b["orders"]==("1" if sleep else "2")
    once=[("game:grain-spelt",1),("game:flour-spelt",1)]
    assert a["stock"]==once and b["stock"]==(once if sleep else [(None,0),("game:flour-spelt",2)])
    for i,(info,actor,row) in enumerate(zip(pair,actors,load("layout")["rows"],strict=True)):
        attrs=[next(p["watched"] for p in people[side] if p["id"]==info["person"]) for side in ("server","client")]
        assert attrs[0]==attrs[1]
        q=day.nav.block(row["q"])
        assert q["inventory"]==q["server"]["inventory"]
        goals=actor["goals"]
        assert all(g["rule"]["active"]==bool(i) and g["rule"]["revision"]==2-i for g in goals)
        if not i:
            assert not actor.get("directions")
        else:
            assert len(actor["directions"])==3
        done=sorted(g["fulfilled"] for g in goals if "fulfilled" in g)
        assert done==([4] if not i else [12] if sleep else [12,32,68]),done
    print("PASS",label,mark["Batch"],mark["Tick"],pair,flush=True)
    return mark


def reload(sleep):
    prefix="sleep" if sleep else "stock"
    if (h.OUT/(prefix+"-after.json")).exists():
        prefix+="-again"
    old=verify(prefix+"-before",sleep)
    pid=h.api("status")["process"]
    world.stop()
    assert world.play()!=pid
    time.sleep(2)
    new=verify(prefix+"-after",sleep)
    assert new["Contract"]==old["Contract"] and new["Context"]==old["Context"] and new["Tick"]>=old["Tick"]


def short():
    day.start()
    day.fixture()
    day.hire(short_first=True)
    day.stock()
    day.launch()


def interrupt():
    day.guard()
    stop=time.monotonic()+80
    while time.monotonic()<stop:
        a,b=day.observe()
        assert a["orders"]=="0" and a["stock"]==[("game:grain-spelt",2),(None,0)]
        if a["activity"]=="Milling":
            save("before-interrupt",[a,b])
            command("villagepact end "+receipt(),"Rights withdrawn.")
            break
        time.sleep(.2)
    else:
        raise AssertionError("No first mill step")
    while time.monotonic()<stop:
        a,b=day.observe()
        assert a["orders"]=="0" and a["energy"]=="90"
        if b["orders"]=="1" and b["energy"]=="82":
            command("time calendarspeedmul 0.01","")
            time.sleep(.8)
            day.guard()
            command("villagepact daystatus","Active agreements 1.")
            people=h.api("entities?code=villagersample:resident-orin")
            save("interrupt-residents",people)
            mark,actors=day.read_checkpoint(load("timeline"),"interrupt")
            a,b=day.observe()
            save("interrupt",dict(mark=mark,actors=actors,residents=[a,b]))
            assert a["activity"]=="Agreement ended" and a["stock"]==[("game:grain-spelt",2),(None,0)]
            assert b["stock"]==[("game:grain-spelt",1),("game:flour-spelt",1)]
            assert all(not g["rule"]["active"] and "fulfilled" not in g for g in actors[0]["goals"])
            assert [g["fulfilled"] for g in actors[1]["goals"] if "fulfilled" in g]==[12]
            for row in load("layout")["rows"]:
                q=day.nav.block(row["q"])
                assert q["inventory"]==q["server"]["inventory"]
                attrs=[next(p["watched"] for p in people[side] if p["id"]==row["id"])
                       for side in ("server","client")]
                assert attrs[0]==attrs[1]
            print("PASS interrupted mill kept its grain, peer made one flour",mark["Tick"])
            return
        time.sleep(.5)
    raise AssertionError("Peer did not mill")


def close_remaining():
    before=verify("last-shift",False)
    command("time add 7 hours","")
    time.sleep(1)
    command("villagepact roster","population 0")
    command("villagepact daystatus","Active agreements 0.")
    day.guard()
    pair=day.observe()
    save("closed-residents",h.api("entities?code=villagersample:resident-orin"))
    mark,actors=day.read_checkpoint(load("timeline"),"closed")
    save("closed",dict(mark=mark,actors=actors,residents=pair))
    assert mark["Tick"]>before["Tick"] and mark["Context"]==before["Context"]
    for old,now,actor in zip(load("last-shift")["residents"],pair,actors,strict=True):
        assert now["activity"]=="Agreement ended" and not int(now["occupant"])
        for key in ("energy","rests","orders","stock"):
            assert old[key]==now[key] or key=="stock" and [tuple(s) for s in old[key]]==now[key]
        assert not actor.get("directions") and not actor.get("step")
        assert all(not g["rule"]["active"] and g["rule"]["revision"]==2 for g in actor["goals"])
    print("PASS no active grants, both inventories unchanged",mark["Tick"])


def finish():
    day.guard()
    command("time calendarspeedmul 5" if (h.OUT/"after-release.json").exists() else "time calendarspeedmul 10","")
    trace=[]
    deadline=time.monotonic()+160
    while time.monotonic()<deadline:
        pair=day.observe()
        if not trace or trace[-1]!=pair:
            trace.append(pair)
            save("shift",trace)
            print([(r["activity"],r["orders"],r["energy"]) for r in pair],flush=True)
        assert not any("suspended" in r["activity"].lower() for r in pair)
        if pair[1]["orders"]=="2" and pair[1]["energy"]=="92":
            command("time calendarspeedmul 0.01","")
            time.sleep(1)
            assert any(r[0]["activity"]=="Agreement ended" and int(r[1]["occupant"]) for r in trace)
            verify("finished",False)
            return
        time.sleep(.6)
    raise AssertionError("Peer did not finish")


if __name__=="__main__":
    assert __debug__ and re.fullmatch("day56-63[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    if "short" in sys.argv[2:]:
        assert sys.argv[2]=="short" and not h.OUT.exists()
    for step in sys.argv[2:]:
        {"release":release,"short":short,"reload":lambda:reload(True),"finish":finish,
         "returned":lambda:reload(False),"closed":close_remaining,"interrupt":interrupt}[step]()

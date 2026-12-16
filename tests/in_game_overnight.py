"""Isolated specialist integration, run from vs-live after in_game_smith start village bind."""
import time
import shutil
import in_game_smith as smith
import re
import sys
import json
from in_game_smith import (
    h, world, home, command, guard, read, load, save, aim, pos, nav, photo, tool,
    inspect_stations, hammer_state, hammer_command,
)

def hire():
    guard()
    command("time calendarspeedmul 0.01","")
    command("time set 20","")
    aim((512052.5,3.75,512034.5),(512051.5,4,512032.5))
    assert not h.api("entities?code=villagersample:resident-bera")["server"]
    actor=tool("vs_spawn_entity",code="villagersample:resident-bera",x=512050.5,y=4.1,z=512030.5)
    time.sleep(1)
    bera=read("bera")[0]
    save("bera",bera)
    assert actor["id"]==bera["id"] and bera["watched"]["village:trade"]=="Smith"
    command("villagepact found Oak","Founded Oak.")
    command("villagepact bed","Selected bed")
    result=h.api("command",dict(text=f"/villagepact offer {bera['id']} smith day",wait_ms=750))
    save("offer",result)
    ticket=next(re.search(r"Considering ([a-f0-9]{32})",r["text"])[1] for r in result["replies"] if r["type"]=="CommandSuccess")
    time.sleep(2.5)
    command("villagepact review "+ticket,"Full 24-hour agreement")
    command("villagepact confirm "+ticket,"Joined Oak.")
    time.sleep(3)
    command("villagepact roster","population 1")
    photo("hired")

def clock():
    data,=list((home/"residents").glob("*/latest.json"))
    return json.loads(data.read_text())

def run(label):
    guard()
    (h.OUT/label).mkdir()
    start=read("bera")[0]
    assert start["watched"]["village:trade"]=="Smith"
    save(label+"-before",inspect_stations())
    save(label+"-initial",dict(door=nav.block(pos(50,27))["server"],status=h.api("status"),resident=start))
    aim((512050.5,4.8,512028.5),(512052.45,4,512030.4))
    command(hammer_command(start),"Copper hammer ordered.")
    record(label)

def record(label):
    began=time.monotonic()
    seen=[]
    scene=last=None
    accelerated=label!="overnight"
    night=accelerated
    morning=fast=heating=False
    while time.monotonic()-began<550:
        guard()
        s,c=read("bera")
        w=s["watched"]
        state=w.get("village:activity","")
        decision=w.get("village:decision","")
        result=w.get("village:result","")
        x,y,z=[s[k] for k in "xyz"]
        t=time.monotonic()-began
        if (state,decision,result)!=last:
            print(round(t,1),round(x-512000,1),round(z-512000,1),state,decision,result,w.get("village:smithProblem",""),flush=True)
            last=state,decision,result
        # Only the world's rate changes. No actor state, placement or inventory commands.
        if not accelerated and (decision=="gather" or result=="gather completed"):
            command("time calendarspeedmul 45","")
            accelerated=True
        if accelerated and not night and (t>0 and ("bed" in state.lower() or state=="Sleeping")):
            command("time calendarspeedmul 1","")
            night=True
        if accelerated and not night and decision=="smelt":
            command("time calendarspeedmul 1","")
            night=True
        view="bed" if state=="Sleeping" or z>512033 else "outside" if z<512027.5 else "inside"
        if view!=scene:
            location={"outside":(512052.5,4,512024.5),"inside":(512052.45,4,512030.4),
                      "bed":(512050.7,4,512032.6)}[view]
            h.api("teleport",dict(zip("xyz",location)))
            scene=view
        h.api("look",dict(x=x,y=y+(.42 if state=="Sleeping" else .83),z=z))
        frame=f"{label}/{len(seen):04}"
        time.sleep(.06)
        photo(frame)
        bed=nav.block(pos(52,34))
        occ=int(bed["server"]["blockEntityData"]["mountedByEntityId"])
        row=dict(at=round(t,2),frame=frame,server=s,client=c,bed=occ,
                 door=nav.block(pos(50,27))["server"],clock=clock())
        seen.append(row)
        with (h.OUT/(label+"-trace.jsonl")).open("a",encoding="utf8") as f:
            f.write(json.dumps(row)+"\n")
        if state=="Sleeping" and not morning and occ==s["id"]:
            save(label+"-bed",bed)
            time.sleep(2)
            photo(label+"-asleep")
            command("time calendarspeedmul 18","")
            morning=True
        if morning and w.get("village:bedLeft") and not fast:
            command("time calendarspeedmul 1","")
            fast=True
        if state.startswith("Cooling") and not getattr(record,"cool",False):
            command("time calendarspeedmul 4" if label=="overnight" else "time calendarspeedmul 2","")
            record.cool=True
        if getattr(record,"cool",False) and decision not in ("cast",""):
            command("time calendarspeedmul 1" if label=="overnight" else "time calendarspeedmul 0.05","")
            record.cool=False
        if label=="second" and decision=="heat" and not heating:
            command("time calendarspeedmul 1","")
            heating=True
        if heating and decision!="heat":
            command("time calendarspeedmul 0.05","")
            heating=False
        if w.get("village:job")=="blocked" or result=="deposit completed": break
        if state.startswith(("Smelting","Heating","Cooling","Sleeping")): time.sleep(.45)
    command("time calendarspeedmul 0.01","")
    save(label+"-after",inspect_stations())
    if label=="overnight": verify(label)
    else: verify_next()

def reopen():
    guard()
    before=hammer_state()
    assert before["watched"]==load("overnight-result")["watched"]
    save("before-reopen",before)
    state=clock()
    save("clock-before",state)
    folder=home/"oak-before-reopen"
    folder.mkdir()
    _,root,path=world.context()
    world.stop()
    shutil.copy2(path,folder/path.name)
    shutil.copytree(root/"Villagers",folder/"Villagers")
    shutil.copytree(home/"residents",folder/"residents")
    shutil.copytree(home/"engine",folder/"engine")
    pid=world.play()
    assert pid!=before["process"]
    save("oak-reopen",dict(process=pid))
    time.sleep(3)
    restored()

def restored():
    smith.check_reopened()
    before=load("before-reopen")["watched"]
    after=load("after-reopen")["watched"]
    for k in ("energy","rests","work-1","fact-1","bedEntered","bedLeft","bedReceipt"):
        assert before["village:"+k]==after["village:"+k],k
    assert clock()==load("clock-before")
    print("PASS energy, rest, typed memory, engine and route index after reload")

def next_order():
    smith.continuing="resumed"
    guard()
    restored()
    first=hammer_state()
    assert not (h.OUT/"second").exists()
    for request,error in ((f"villagepact hammer {first['actor']}","Order already recorded"),
                          (hammer_command(read("bera")[0]),"Missing firewood")):
        command(request,error,True)
        assert hammer_state()==first and clock()==load("clock-before")
    command("testdoor restock","Fresh timber")
    until=time.monotonic()+200
    command("time calendarspeedmul 1","")
    while float(nav.block(pos(47,30))["server"]["blockEntityData"]["fuelBurnTime"])>0:
        guard()
        assert time.monotonic()<until
        time.sleep(1)
    cold_hearth()
    run("second")

def cold_hearth():
    # Native smouldering continues after fuel reaches zero. Observe the real cooldown.
    until=time.monotonic()+80
    command("time calendarspeedmul 8","")
    try:
        while (nav.block(pos(47,30))["server"]["blockEntityData"]["canIgniteFuel"]!="False" or
               nav.block(pos(47,32))["server"]["blockEntityData"]["burning"]!="0"):
            guard()
            assert time.monotonic()<until,"Hearth is still smouldering"
            time.sleep(.5)
    finally:
        command("time calendarspeedmul 0.05","")

def verify_next():
    smith.continuing="resumed"
    before=load("before-reopen")
    after=hammer_state()
    save("second-result",after)
    w=after["watched"]
    rows=[json.loads(x) for x in (h.OUT/"second-trace.jsonl").read_text().splitlines()]
    order=w["village:smithOrder"]
    assert before["actor"]==after["actor"] and before["watched"]["village:smithOrder"]!=order
    assert w["village:fact-1"]==before["watched"]["village:fact-1"]
    assert json.loads(w["village:fact-2"])["Ticket"]==order and "hammer" in w["village:work-2"]
    assert int(w["village:orders"])==2 and int(w["village:rests"])==1
    assert int(w["village:energy"])==int(before["watched"]["village:energy"])-14
    person,=clock()["People"].values()
    assert person["Completed"]==2 and person["Last"]==order and not person["Pending"]
    assert all(not x["bed"] and x["server"]["watched"]["village:smithOrder"]==order for x in rows)
    assert all(x["server"]["id"]==x["client"]["id"]==before["actor"] for x in rows)
    command("testdoor inspect","Door closed")
    guard()
    print("PASS second order after reopen with same agreement, energy, actor and two products",order)

def verify(label):
    rows=[json.loads(x) for x in (h.OUT/(label+"-trace.jsonl")).read_text().splitlines()]
    worker=load("bera")
    assert all(a["id"]==worker["id"] and a["watched"]["village:identity"]==worker["watched"]["village:identity"]
               for row in rows for a in (row["server"],row["client"]))
    last=rows[-1]["server"]["watched"]
    assert last["village:result"]=="deposit completed",last.get("village:smithProblem",last["village:activity"])
    result=hammer_state()
    save(label+"-result",result)
    w=result["watched"]
    order=w["village:smithOrder"]
    assert all(r["server"]["watched"]["village:smithOrder"]==order for r in rows)
    sleep=[i for i,r in enumerate(rows) if r["bed"]==worker["id"] and r["server"]["watched"].get("village:dayAction")=="rest"]
    assert sleep and not rows[-1]["bed"]
    assert len({json.dumps(rows[i]["server"]["villagerInventory"],sort_keys=True) for i in sleep})==1
    assert all(rows[i]["server"]["watched"]["village:decision"]=="rest" for i in sleep)
    assert all(rows[i]["server"]["villagerInventory"]==rows[i]["client"]["villagerInventory"] for i in sleep)
    assert float(w["village:bedLeft"])//24 > float(w["village:bedEntered"])//24
    assert int(w["village:rests"])==1 and int(w["village:orders"])==1
    assert any(r["server"]["watched"].get("village:result")=="gather completed" for r in rows[:sleep[0]+1])
    assert any(r["server"]["watched"].get("village:decision")=="shape" for r in rows[sleep[-1]+1:])
    for i in sleep:
        person,=rows[i]["clock"]["People"].values()
        assert person["Order"]==order and person["Pending"]==w["village:bedReceipt"]
    member,=clock()["People"].values()
    assert member["Last"]==order and member["Order"] is None and member["Completed"]==1
    assert json.loads(w["village:fact-1"])["Ticket"]==order and "hammer" in w["village:work-1"]
    assert any(r["door"]["blockEntityData"]["opened"]=="True" for r in rows)
    command("testdoor inspect","Door closed")
    guard()
    print("PASS native bed, same overnight order, delivery and work memory",order,len(sleep))

if __name__=="__main__":
    assert __debug__ and re.fullmatch("smith23-[a-z0-9]+",sys.argv[1]) and home.name==sys.argv[1]
    world.select("run/paired/"+sys.argv[1])
    for op in sys.argv[2:]:
        {"hire":hire,"run":lambda:run("overnight"),"verify":lambda:verify("overnight"),
         "reopen":reopen,"restored":restored,"second":next_order,"check":verify_next}[op]()

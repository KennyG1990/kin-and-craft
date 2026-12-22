"""#66 isolated intervention. Never change the actual mod or patch a running world."""
import re
import shutil
import sys
import time

import in_game_day as day
from in_game_mill import MOD, command, h, home, load, nav, save, world


def prepare(suffix):
    assert re.fullmatch("day56-[a-z0-9]+", suffix)
    world.select("run/paired/"+suffix)
    assert not h.OUT.exists()
    day.MOD = home/("fixture-"+suffix)
    dst = day.MOD/"Villagers"
    assert not day.MOD.exists()
    shutil.copytree(MOD/"Villagers", dst)

    def change(name, old, new):
        path = dst/name
        data = path.read_bytes()
        assert data.count(old) == 1
        path.write_bytes(data.replace(old, new))

    # Same work at t=0 prevents a pre-shift scouting trip. Both keep permission,
    # the same schedule and a real usable bed. Withhold only one bed introduction.
    change("DayHost.cs", b"Station(words[2],8)", b"Station(words[2],0)")
    change("DayHost.cs", b'new DayWindow("mill",4+offset,', b'new DayWindow("mill",0,')
    change("DayPlan.cs", b"var lead = await engine.Call",
           b'if (w.Duty=="rest" && r!=plan.Residents[0]) continue; var lead = await engine.Call')
    day.start()
    day.fixture()
    day.hire()
    day.stock()
    day.launch()


def compare():
    day.guard()
    rows = load("layout")["rows"]
    x,y,z = rows[0]["q"]
    h.api("teleport",dict(x=x+3.5,y=y,z=z+13.5))
    time.sleep(.8)
    h.api("look",dict(x=x+3,y=y,z=z+6))
    trace = []
    sleeping = False
    deadline = time.monotonic()+270
    while time.monotonic()<deadline:
        pair = day.observe()
        if not trace or trace[-1]!=pair:
            trace.append(pair)
            save("comparison", trace)
            print([(p["person"],p["activity"],p["energy"],p["occupant"]) for p in pair],flush=True)
        first,other = pair
        assert not int(other["occupant"]) and other["rests"]=="0" and other["activity"]!="Walking to bed"
        assert all("suspended" not in p["activity"].lower() for p in pair)
        if not sleeping and int(first["occupant"])==first["person"]:
            assert first["activity"]=="Sleeping" and all(p["energy"]=="82" and p["orders"]=="1" for p in pair)
            day.guard()
            h.screen("one-asleep")
            sleeping = True
        if sleeping and first["rests"]=="1" and first["activity"]=="Between commitments":
            # Freeze only for inspection after the sleep window closes.
            if check(pair, rows):
                return
        time.sleep(.65)
    raise AssertionError("Missing confirmed comparison")


def check(pair, rows):
    import json
    directory = load("timeline")
    assert re.fullmatch("[A-F0-9]{24}",directory)
    if json.loads((home/"days"/directory/"latest.json").read_bytes())["Tick"]<56:
        return False
    command("time calendarspeedmul 0.5","")
    day.guard()
    label = "comparison-final"
    people = h.api("entities?code=villagersample:resident-orin")
    save(label+"-residents",people)
    mark,actors = day.read_checkpoint(directory,label)
    assert 56<=mark["Tick"]<60
    for index,(resident,actor,row) in enumerate(zip(pair,actors,rows,strict=True)):
        states = [next(p["watched"] for p in people[side] if p["id"]==resident["person"])
                  for side in ("server","client")]
        assert states[0]==states[1]
        assert resident["energy"]==("82" if index else "100")
        assert resident["stock"]==[("game:grain-spelt",1),("game:flour-spelt",1)]
        q = nav.block(row["q"])
        assert q["inventory"]==q["server"]["inventory"] and int(resident["occupant"])==0
        leads = {d["report"]["goalId"]:d["checkedAt"] for d in actor["directions"]}
        assert leads==({"window/0":0,"window/60":0} if index else
                       {"window/0":0,"window/60":0,"window/24":24}),leads
        done = {g["rule"]["start"]:g.get("fulfilled") for g in actor["goals"]}
        assert done=={0:0,24:None if index else 24,60:None},done
    save(label,dict(mark=mark,actors=actors,residents=pair))
    print("PASS same windows, first visit at 24, only guided resident slept",mark["Tick"])
    return True


if __name__=="__main__":
    assert __debug__ and len(sys.argv)==2
    prepare(sys.argv[1])
    compare()

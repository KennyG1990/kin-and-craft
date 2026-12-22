"""#52. After the four trade orders, before saving. Run from vs-live with its game lock."""
from in_game_trades import (h,nav,world,load,save,roster,command,delivery,read,membership,photo,
                            check_source,guard,trades,SITES)
import in_game_carpentry as carpenter
import route_probe as probe
from in_game_routes import viable
from housing_fixture import plan, source, ORIGINAL, BASE
import json
import re
import sys
import time

PEOPLE = [name for name,*_ in SITES if name not in ORIGINAL]
DUTY = dict(Orin="mill",Nell="garden",Elsa="weave",Nico="carpentry")
CELLS, BEDS = plan()
SITES_BY_PERSON = {k:(BASE+x,4,BASE+z,face) for k,(x,z,face) in ORIGINAL.items()}
SITES_BY_PERSON.update(dict(zip(PEOPLE,BEDS,strict=True)))


def check():
    name,root,pid = probe.active()
    assert not h.api("failures")["failures"]
    assert (root/"HousingFixture"/"Homes.cs").read_text()==source(name)
    return pid


def place():
    assert guard() and load("source36")==check_source()
    assert roster("housing-before")==load("boards-after-roster")
    name, root, pid = probe.active()
    folder = root/"HousingFixture"
    folder.mkdir()
    (folder/"modinfo.json").write_text(json.dumps(dict(type="code",modid="housingfixture",
        name="HousingFixture",version="0.0.1",dependencies={"game":"1.22.0"})))
    (folder/"Homes.cs").write_text(source(name))
    joined = h.editor("open",{"mod":str(folder)})
    save("housing-join",joined)
    assert joined["joined"] and not joined["engineRelaunched"] and check()==pid
    command("testhousing place","Housing blocks "+str(len(CELLS)))
    command("testhousing place","Would overwrite",True)
    inspect("built")


def inspect(label):
    check()
    command("testhousing verify","Housing blocks "+str(len(CELLS)))
    blocks = []
    for x,y,z,face in SITES_BY_PERSON.values():
        dx,dz = dict(south=(0,1),north=(0,-1),east=(1,0),west=(-1,0))[face]
        for part,pos in (("head",(x,y,z)),("feet",(x+dx,y,z+dz))):
            view = nav.block(pos)
            trades.check_identity(view,"game:bed-wood-"+part+"-"+face)
            if part=="head":
                assert view["blockEntity"]==view["server"]["blockEntity"]=="BlockEntityBed"
            blocks.append([*pos,view["block"]])
    assert len({tuple(r[:3]) for r in blocks})==60
    save(label+"-beds",blocks)
    print("Both sides have 30 complete separate beds")


def visit(name):
    # Move only the fixture player to a clear nearby post to talk. Never move an NPC.
    row = read(name.lower())[0]
    for x,z in ((51,7),(49,13),(53,26),(60,26),(68,26),(72,14),(62,10),(62,14),(72,6)):
        if (BASE+x+.5-row["x"])**2+(BASE+z+.5-row["z"])**2>100:
            continue
        if any(nav.block((BASE+x,y,BASE+z))["id"] for y in (4,5)):
            continue
        h.api("teleport",dict(x=BASE+x+.5,y=4,z=BASE+z+.5))
        time.sleep(.45)
        return row
    raise AssertionError("No safe meeting point for "+name)


def select(index):
    x,y,z,_ = BEDS[index]
    delivery.aim((x,3.75,z),(x-.5,y,z+.5))
    command("villagepact bed",f"Selected bed {x-BASE}, {y}, {z-BASE}.")


def challenge():
    check()
    select(0)
    command("testhousing cover","Trial cover")
    x,y,z,_ = BEDS[0]
    trades.check_identity(nav.block((x,y+1,z)),"game:planks-oak-we")
    command("villagepact bed","Look at the head",True)
    resident = visit(PEOPLE[0])
    command(f"villagepact offer {resident['id']} home","Select a free bed first",True)
    command("testhousing uncover","Trial uncover")
    trades.check_identity(nav.block((x,y+1,z)),"game:air")
    command("villagepact roster","population 4 ")
    select(0)
    visit(PEOPLE[0])
    ticket = membership.offer("covered52","home",PEOPLE[0].lower())
    command("villagepact review "+ticket,"Housing only. No work.")
    command("testhousing cover","Trial cover")
    command("villagepact confirm "+ticket,"Offer changed",True)
    command("testhousing uncover","Trial uncover")
    command("villagepact roster","population 4 ")


def house(start=0):
    assert 0<=start<len(PEOPLE) and guard() and check_source()==load("source36")
    assert all((h.OUT/f"lodging{i}-confirmed.json").is_file() for i in range(start))
    command("villagepact roster",f"population {4+start} ")
    for i,name in enumerate(PEOPLE[start:],start):
        check()
        label = "lodging"+str(i)
        assert not (h.OUT/(label+"-ticket.json")).exists()
        select(i)
        resident = visit(name)
        assert resident["watched"]["village:identity"]==load("before36-roster")[name]["village:identity"]
        ticket = membership.offer(label+"-ticket","home",name.lower())
        command("villagepact review "+ticket,"Housing only. No work.")
        command("villagepact confirm "+ticket,"Joined Oak. Receipt "+ticket)
        save(label+"-confirmed",dict(name=name,ticket=ticket,bed=BEDS[i]))
        if i==0:
            command("villagepact confirm "+ticket,"Joined previously.")
            command("villagepact boards "+str(resident["id"]),"Need a nearby contracted carpenter",True)
            x,y,z,_ = BEDS[0]
            delivery.aim((x,3.75,z),(x-.5,y,z+.5))
            command("villagepact bed","Look at the head",True)
        print(i+1,"of 26",name,flush=True)
    command("villagepact roster","population 30 ")


def grants(label):
    check()
    rows = roster(label+"-members")
    assert rows==load("boards-after-roster")
    evidence = {}
    for i in range(30):
        result = h.api("command",dict(text="/testhousing "+str(i),wait_ms=350))
        replies = [r["text"] for r in result["replies"] if r["type"]=="CommandSuccess"
                   and r["text"].startswith("Housing "+str(i)+" ")]
        assert len(replies)==1, result
        _,_,identity,duty,x,y,z,ticket,token = replies[0].split()
        name, = [n for n,r in rows.items() if r["village:identity"]==identity]
        assert name not in evidence and duty==DUTY.get(name,"home")
        assert (int(x),int(y),int(z))==SITES_BY_PERSON[name][:3]
        assert re.fullmatch("[0-9a-f]{32}",ticket) and re.fullmatch("[0-9a-f]{64}",token)
        if name in PEOPLE:
            assert ticket==load(f"lodging{PEOPLE.index(name)}-confirmed")["ticket"]
        evidence[name]=[identity,duty,x,y,z,ticket,token]
    assert len(evidence)==30 and all(len({r[i] for r in evidence.values()})==30 for i in (0,5,6))
    save(label+"-grants",evidence)
    print("PASS 30 distinct active grants, residents, tickets and decisions")
    return evidence


def reload():
    inspect("occupied")
    grants("occupied")
    carpenter.reopen(housed=True)
    inspect("restored")
    assert load("occupied-beds")==load("restored-beds")
    assert grants("restored")==load("occupied-grants")


def routes():
    pid = check()
    if not (nav.context()[1]/"RouteProbe").exists():
        assert probe.join()==pid
    rows = []
    for name,(x,y,z,face) in SITES_BY_PERSON.items():
        actor = read(name.lower())[0]
        identity = actor["watched"]["village:identity"]
        assert identity==load("restored-grants")[name][0]
        paths = probe.measure(pid,actor["id"],identity,(x,y,z),"game:bed-wood-head-"+face)
        rows.append(dict(name=name,position=[x,y,z],paths=paths,roundtrip=viable(paths)))
    save("bed-paths",rows)
    assert all(r["roundtrip"] for r in rows), [r for r in rows if not r["roundtrip"]]
    print("PASS one round trip path to every assigned bed")


if __name__=="__main__":
    assert re.fullmatch("trades36-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    {"place":place,"challenge":challenge,"house":house,"reload":reload,"routes":routes}[sys.argv[2]]()

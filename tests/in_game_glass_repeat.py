"""#123. One Enno, two batches, a spent furnace and real firebrick recovery.

Run from vs-live with an isolated Society Sim home, game lock and condition.py start.
"""
import json
import re
import shutil
import sys
import time

import in_game_glass as g
from in_game_glass import (world,h,load,save,guard,tool,command,aim,nav,read,photo,
                           BLOOMERY_POS,CHIMNEY_POS,BLOOMERY_STAND,SUPPLY_CHEST,
                           SUPPLY_STAND,STORE_CHEST,STORE_STAND,ENNO_SPAWN)
from in_game_overnight import clock


SHORT=g.abs_pos(70,4,31)
# The look API adds half a block on each axis. Target just below the surface.
FLOOR=(512072,3.48,512030)
BED=g.abs_pos(75,4,19)
RESERVE=6
CONTROL=r"""
        if(op=="control")
        {
            var centre=bloomeryPos.ToVec3d().Add(1.65,.35,1.65);
            if(map.GetBlock(bloomeryPos).Code?.Path!="bloomerybase-north" ||
                w.GetEntitiesAround(centre,4,4,e=>e is EntityItem).Length>0)
                return TextCommandResult.Error("Occupied");
            var sample=w.SpawnItemEntity(new ItemStack(w.GetBlock(new AssetLocation("game:glass-plain")),3),
                centre,new Vec3d());
            return TextCommandResult.Success("Control "+sample.EntityId);
        }
"""
WITNESS=r"""
        api.Event.OnEntitySpawn+=e=>{
            if(e is EntityItem item && e.Pos.SquareDistanceTo(512072.5,4.5,512030.5)<5)
                api.Logger.Notification("Glass witness {0} {1} {2}",e.EntityId,
                    item.Slot.Itemstack.Collectible.Code,item.Slot.StackSize);
        };
"""


def control(reopened=False):
    view=tool("vs_entities",code="game:item",condition_id=load("control-id"),
              condition_world=guard(reopened)[0])
    for side in ("server","client"):
        item,=view[side]
        assert item["droppedStack"]==dict(code="game:glass-plain",count=3)
    return view


def install():
    name,root=guard()
    mod=root/"Villagers"
    if not mod.exists():
        shutil.copytree(g.MOD/"Villagers",mod)
        joined=h.editor("open",dict(mod=str(mod)))
        save("villagers-open",joined)
    joined=load("villagers-open")
    assert joined.get("joined") and not joined["engineRelaunched"]
    assert all(f.read_bytes()==(mod/f.relative_to(g.MOD/"Villagers")).read_bytes()
               for f in (g.MOD/"Villagers").rglob("*") if f.is_file())
    target=mod/"assets/villagersample/config/arrivals.json"
    initial=json.loads(target.read_text(encoding="utf8"))
    assert initial["enno"]==90 and not h.api("entities?code=villagersample:resident-enno")["server"]
    initial["enno"]=32
    mode=h.api("compile")["applyOnSave"]
    try:
        h.api("compile/mode",dict(applyOnSave=False))
        assert not h.api("compile")["applyOnSave"]
        target.write_text(json.dumps(initial,indent=2)+"\n",encoding="utf8")
        report=tool("vs_compile",mod="Villagers")
        save("energy-compile",report)
        row,=report["mods"]
        assert report["ok"] and row["content"]["files"]==["villagersample/config/arrivals.json"]
        assert row["content"]["server"]==row["content"]["client"]=="applied"
    finally:
        guard()
        h.api("compile/mode",dict(applyOnSave=mode))
    cells,_=nav.layout()
    stock="ore-quartz:4 charcoal:1 firestarter:1 pickaxe-copper:1 burnedbrick-fire:11"
    src=g.build_fixture(name,cells,RESERVE,[("short",70,31,"chest-south",stock)])
    src=src.replace('        if (op == "count-bricks")',CONTROL+'        if (op == "count-bricks")')
    src=src.replace('        api.ChatCommands.Create("glassfix")',WITNESS+'        api.ChatCommands.Create("glassfix")')
    assert src.count("Glass witness")==1 and src.count("Control ")==1 and "rebuild-bloomery" not in src
    folder=root/"GlassFixture"
    folder.mkdir()
    (folder/"modinfo.json").write_text(json.dumps(dict(type="code",modid="glassfixture",
        name="GlassFixture",version="0.0.1",dependencies={"game":"1.22.0"})))
    (folder/"Fixture.cs").write_text(src,encoding="utf8")
    result=h.editor("open",dict(mod=str(folder)))
    save("fixture-open",result)
    assert result.get("joined") and not result["engineRelaunched"],str(result)[:800]
    guard()


def setup():
    guard()
    command("testplot","Player clear")
    command("testlayout","differences 0")
    command("testdoor survey","Ready 12")
    command("testdoor equip","Equipped 12")
    command("time calendarspeedmul 0.01","")
    command("time set 20","")
    spawn=tool("vs_spawn_entity",code="villagersample:resident-enno",**dict(zip("xyz",ENNO_SPAWN)))
    time.sleep(1)
    actor=read("enno")[0]
    assert actor["id"]==spawn["id"] and actor["watched"]["village:energy"]=="32"
    save("enno",actor)
    aim(BLOOMERY_POS,BLOOMERY_STAND)
    command("villagepact found Oak","Founded Oak.")
    command("villagepact glass "+str(actor["id"]),"Need a nearby contracted glassmaker.",True)
    g.offer_and_hire(actor,str(actor["id"]),"grant",SUPPLY_STAND)
    h.wait(lambda:read("enno")[0]["watched"]["village:energy"]=="24",12)
    save("enrolled",clock())
    g.check_supply(20,False,300,False,16,16,"initial",bricks=RESERVE)
    g.wait_bloomery([],"0")
    reply=h.api("command",dict(text="/glassfix control",wait_ms=650))
    save("control-id",int(next(r["text"].split()[1] for r in reply["replies"] if r["text"].startswith("Control "))))
    save("control",control())
    print("PASS enrollment, real stock, loose glass control")


def stock(key,reopened=False):
    name=guard(reopened)[0]
    row={}
    for label,p in (("short",SHORT),("supply",SUPPLY_CHEST),("store",STORE_CHEST)):
        view=tool("vs_get_block",x=p[0],y=p[1],z=p[2],condition_world=name)
        items=view["server"]["inventory"]["slots"]
        assert [{k:v for k,v in i.items() if k!="condition"} for i in items]==view["inventory"]["slots"]
        row[label]=items
    save(key+"-stock",row)
    return row


def select(chest):
    aim(chest,SUPPLY_STAND if chest==SUPPLY_CHEST else (512070.5,4,512029.5))
    command("villagepact supply","Selected supply at ")
    aim(STORE_CHEST,STORE_STAND)
    command("villagepact store","Selected store at ")
    aim(FLOOR,BLOOMERY_STAND)


def dispatch(batch):
    guard()
    assert batch in (1,2) and not (h.OUT/f"start-{batch}.json").exists()
    who=str(load("enno")["id"])
    request="villagepact glass "+who
    if batch==1:
        stock("before")
        g.dispatch_glass(who)
    else:
        first=load("end-1")
        ticket=first["watched"]["village:glassOrder"]
        select(SHORT)
        command(request,"Order already recorded",True)
        command(request+" "+ticket,"Need 12 firebricks",True)
        select(SUPPLY_CHEST)
        aim((512071,3.48,512030),BLOOMERY_STAND)
        command(request+" "+ticket,"Look at an empty",True)
        assert stock("denied")==load("end-1-stock")
        assert read("enno")[0]["watched"]["village:glassOrder"]==ticket
        assert clock()==load("end-1-clock")
        aim(FLOOR,BLOOMERY_STAND)
        command(request+" "+ticket,"Glassmaking ordered.")
    actor=read("enno")[0]
    save(f"start-{batch}",actor)
    assert actor["watched"]["village:energy"]==("24" if batch==1 else "72")
    assert actor["watched"]["village:glassOrder"]


def take_picture(key,actor,bed=False):
    stand=(512074.5,4,512020.5) if bed else (512075.45,4,512029.4)
    h.api("teleport",dict(zip("xyz",stand)))
    time.sleep(.16)
    h.api("look",dict(x=actor["x"],y=actor["y"]+(.4 if bed else .75),z=actor["z"]))
    time.sleep(.16)
    photo(key)


def watch(batch):
    label=f"end-{batch}"
    original=load("enno")
    current=load(f"start-{batch}")["watched"]["village:glassOrder"]
    seen=set()
    last=None
    started=time.monotonic()
    with (h.OUT/f"batch-{batch}.jsonl").open("x",encoding="utf8") as trace:
        try:
            while time.monotonic()-started<220:
                guard()
                actor,client=read("enno")
                for row in (actor,client):
                    assert row["id"]==original["id"] and row["alive"]
                    assert row["watched"]["village:identity"]==original["watched"]["village:identity"]
                w=actor["watched"]
                assert w["village:glassOrder"]==current
                verb=w.get("village:decision","")
                act=w.get("village:activity","")
                state=(verb,act.split(" ·")[0],w.get("village:result"),w["village:energy"])
                if state!=last:
                    print(batch,round(time.monotonic()-started,2),*state,flush=True)
                    last=state
                trace.write(json.dumps(dict(server=actor,client=client,elapsed=time.monotonic()-started))+"\n")
                trace.flush()
                assert w.get("village:job")!="blocked",w.get("village:glassProblem",act)
                if verb in ("take_bricks","craft_base","craft_chimney","place_base","place_chimney","load",
                            "break_bloomery","collect","stow_tool") and verb not in seen:
                    if verb=="collect":
                        entities=h.api("entities?code=game:item")["server"]
                        drops=[]
                        for item in entities:
                            if abs(item["x"]-512072.5)<4 and abs(item["z"]-512030.5)<4:
                                drops.append(h.api("entities?code=game:item&condition_id="+str(item["id"])+
                                                   "&condition_world="+load("initial")["world"]))
                        save(f"drops-{batch}",drops)
                    if verb in ("place_base","place_chimney","load","break_bloomery"):
                        save(f"site-{batch}-{verb}",[nav.block(p) for p in (BLOOMERY_POS,CHIMNEY_POS)])
                        take_picture(f"glass-{batch}-{verb}",actor)
                    seen.add(verb)
                if verb=="fire" and "lit" not in seen:
                    save(f"lit-{batch}",g.wait_bloomery([(0,"game:charcoal",1),(1,"game:ore-quartz",4)],"1"))
                    seen.add("lit")
                    command("time calendarspeedmul "+("5" if batch==1 else "18"),"")
                if batch==1 and verb=="fire" and "awake" in seen and "resumed" not in seen:
                    command("time calendarspeedmul 3","")
                    seen.add("resumed")
                if batch==1 and act=="Sleeping" and "bed" not in seen:
                    command("time calendarspeedmul 0.1","")
                    bed=nav.block(BED)
                    assert int(bed["server"]["blockEntityData"]["mountedByEntityId"])==actor["id"]
                    assert w["village:energy"]=="20"
                    save("asleep",dict(bed=bed,actor=actor,sim=clock()))
                    take_picture("glass-1-bed",actor,True)
                    command("time calendarspeedmul 15","")
                    seen.add("bed")
                if batch==1 and w.get("village:bedLeft") and "awake" not in seen:
                    command("time calendarspeedmul 0.01","")
                    seen.add("awake")
                if w.get("village:result")=="fire completed" and "fired" not in seen:
                    command("time calendarspeedmul 0.01","")
                    seen.add("fired")
                if w.get("village:result")=="deposit completed" and w["village:job"]=="done" and w==client["watched"]:
                    break
                time.sleep(.12)
            else:
                raise TimeoutError(label)
        finally:
            guard()
            command("time calendarspeedmul 0.01","")
    save(label,actor)
    save(label+"-clock",clock())
    stock(label)
    save(label+"-foreign",control())
    assert w["village:orders"]==str(batch) and w["village:energy"]==("72" if batch==1 else "50")
    assert not w.get("village:unsettled")
    assert all(nav.block(p)["server"]["block"]=="game:air" for p in (BLOOMERY_POS,CHIMNEY_POS))
    g.check_store_glass(batch*2,label)
    print("PASS",batch,"recovered",w.get("village:glassBricks"),"bricks")


def check_batches():
    logs=g.log_lines()
    actions=[]
    drops={}
    for line in logs:
        m=re.search(r"Village Society Sim (intent|receipt) ([a-f0-9]{64}) (\w+) (\w+)",line)
        if m:
            actions.append(m.groups())
        m=re.search(r"Glass witness (\d+) (game:[\w-]+) (\d+)",line)
        if m:
            key=int(m[1])
            assert key not in drops
            drops[key]=dict(code=m[2],count=int(m[3]))
    assert len(actions)%2==0
    recorded=[]
    tokens=set()
    for intent,result in zip(actions[::2],actions[1::2]):
        assert intent[0]=="intent" and result[0]=="receipt" and intent[1:3]==result[1:3]
        assert intent[1] not in tokens
        tokens.add(intent[1])
        if intent[2]!="walk":
            recorded.append(intent[2] if result[3]=="completed" else intent[2]+"-"+result[3])
        else:
            assert result[3]=="completed"
    tail=["fire","break_bloomery","collect","stow_tool","deposit"]
    assert recorded==["gather","load","fire-declined","rest"]+tail+[
        "take_bricks","craft_base","craft_chimney","place_base","place_chimney","gather","load"]+tail,recorded
    foreign=load("control-id")
    assert drops.pop(foreign)==dict(code="game:glass-plain",count=3)
    balance=RESERVE
    orders=set()
    person,=load("enrolled")["People"]
    for n in (1,2):
        w=load(f"end-{n}")["watched"]
        ticket=w["village:glassOrder"]
        assert ticket==load(f"start-{n}")["watched"]["village:glassOrder"] and ticket not in orders
        orders.add(ticket)
        sim=load(f"end-{n}-clock")["People"][person]
        assert sim["Last"]==ticket and sim["Completed"]==n and sim["Grant"]==load("enrolled")["People"][person]["Grant"]
        assert not any(sim[k] for k in ("Sleep","Order","Pending"))
        assert w["village:rests"]=="1" and float(w["village:bedLeft"])>float(w["village:bedEntered"])
        totals={}
        seen=set()
        for view in load(f"drops-{n}"):
            s,=view["server"]
            c,=view["client"]
            key=s["id"]
            part=s["droppedStack"]
            assert key==c["id"] and key not in seen and part==c["droppedStack"]
            seen.add(key)
            if key==foreign:
                assert part==dict(code="game:glass-plain",count=3)
                continue
            assert drops.pop(key)==part
            totals[part["code"]]=totals.get(part["code"],0)+part["count"]
        bricks=int(w["village:glassBricks"])
        assert foreign in seen and totals=={"game:burnedbrick-fire":bricks,"game:glass-plain":2}
        balance+=bricks-(12 if n==2 else 0)
        box=load(f"end-{n}-stock")
        assert box["short"]==load("before-stock")["short"]
        assert [(s["code"],s["count"]) for s in box["supply"] if s["count"]]==[
            ("game:ore-quartz",16-4*n),("game:charcoal",16-n),("game:firestarter",1),
            ("game:pickaxe-copper",1),("game:burnedbrick-fire",balance)]
        for index,base in [(2,20),(3,300)]:
            assert box["supply"][index]["condition"]==dict(nominal=base,remaining=base-n,explicitWear=True)
        assert sum(s["count"] for s in box["store"] if s["code"]=="game:glass-plain")==n*2
    assert not drops,drops
    save("audit",dict(actions=recorded,tokens=len(tokens),balance=balance))
    print("PASS",len(tokens),"intents paired with receipts, both native drop sets and balances",balance,flush=True)


def verify(label,reopened):
    guard(reopened)
    expected=load("end-2")
    for resident in read("enno"):
        assert resident["id"]==expected["id"] and resident["alive"]
        assert resident["villagerInventory"]==expected["villagerInventory"]
        assert not any(i["count"] for i in resident["villagerInventory"]["slots"])
        for key in ("identity","glassOrder","glassSite","glassBricks","orders","job","rests","energy",
                    "bedEntered","bedLeft","result","fact-1","work-1"):
            k="village:"+key
            assert resident["watched"][k]==expected["watched"][k],k
        assert not resident["watched"].get("village:unsettled")
    assert clock()==load("end-2-clock")
    assert stock(label,reopened)==load("end-2-stock")
    assert all(nav.block(p)["server"]["block"]==nav.block(p)["block"]=="game:air" for p in (BLOOMERY_POS,CHIMNEY_POS))
    assert int(nav.block(BED)["server"]["blockEntityData"]["mountedByEntityId"])==0
    save(label+"-resident",read("enno"))
    save(label+"-foreign",control(reopened))
    assert not h.api("failures")["failures"]
    print("PASS",label,"identity, work, empty pack, tools, glass, bricks, bed, site and simulation",flush=True)


def backup(label):
    _,root,path=world.context()
    dest=g.home/label
    dest.mkdir()
    shutil.copy2(path,dest/path.name)
    for folder in (root/"Villagers",g.home/"residents",g.home/"engine"):
        shutil.copytree(folder,dest/folder.name)


def reopen():
    guard()
    check_batches()
    verify("pre-save",False)
    shutil.copytree(h.logs_dir(),h.OUT/"first-logs")
    world.stop()
    backup("finished")
    pid=world.play()
    assert pid!=load("initial")["process"]
    save("glass-reopen",dict(process=pid))
    time.sleep(3)
    restored()


def restored():
    guard(True)
    command("time calendarspeedmul 0.01","")
    verify("restored",True)
    aim(STORE_CHEST,STORE_STAND)
    request="villagepact glass "+str(load("enno")["id"])
    command(request,"Order already recorded",True)
    command(request+" "+load("end-1")["watched"]["village:glassOrder"],"Order already recorded",True)
    verify("after-replay",True)


def lost_chimney():
    # Destructive counterexample only after preserving and checking the good save.
    guard(True)
    assert (g.home/"finished"/world.context()[2].name).is_file()
    assert load("after-replay-stock")==load("end-2-stock")
    assert load("audit")["balance"]>=12,"Need twelve remaining bricks for a third order"
    previous=load("end-2")
    assert clock()==load("end-2-clock")
    g.dispatch_glass(str(previous["id"]),previous["watched"]["village:glassOrder"])
    h.wait(lambda:read("enno")[0]["watched"].get("village:decision")=="fire" and
           nav.block(BLOOMERY_POS)["server"]["blockEntityData"].get("burning")=="1",65)
    guard(True)
    command("glassfix spoil-bloomery","Removed lit bloomery chimney")
    def blocked():
        a,b=read("enno")
        if a["watched"].get("village:job")=="blocked" and a["watched"]==b["watched"]:
            return a
    actor=h.wait(blocked,15)
    save("lost-chimney",actor)
    after=stock("lost-chimney",True)
    assert actor["watched"]["village:orders"]=="2"
    assert "chimney" in actor["watched"]["village:glassProblem"].lower()
    assert after["store"]==load("end-2-stock")["store"]
    assert after["supply"][4]["count"]==load("audit")["balance"]-12
    assert not h.api("failures")["failures"]
    print("PASS interrupted third batch refused, earlier deliveries intact")


def main():
    assert __debug__ and re.fullmatch("drop442[a-z0-9]+",sys.argv[1])
    assert g.home.name=="glass123"+sys.argv[1][7:]
    world.select("run/paired/"+sys.argv[1])
    for op in sys.argv[2:]:
        {"install":install,"setup":setup,"first":lambda:dispatch(1),"second":lambda:dispatch(2),
         "watch1":lambda:watch(1),"watch2":lambda:watch(2),"audit":check_batches,
         "reopen":reopen,"restored":restored,"lost-chimney":lost_chimney}[op]()


if __name__=="__main__":
    main()

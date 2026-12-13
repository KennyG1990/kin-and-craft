"""One smith, one disposable village, one order. Run from the sibling vs-live checkout."""
import base64
import os
from pathlib import Path
import json
import re
import sys
import time
import shutil
from in_game_mill import h, world, nav, load, save, MOD, home, tool, condition, doors, trades
from shift import command, photo, read
from player_recovery import join

def pos(x,z):
    return (512000+x,4,512000+z)

RESTOCK=r"""        if (op=="withhold" || op=="replace")
        {
            var benchPos=new BlockPos(512050,4,512032,0);
            if (w.Claims.TestAccess(player,benchPos,EnumBlockAccessFlags.Use)!=EnumWorldAccessResponse.Granted ||
                w.BlockAccessor.GetBlockEntity(benchPos) is not IBlockEntityContainer bench ||
                bench.Inventory.Count!=16 || bench.Inventory.HasOpened(player) || bench.Inventory.PutLocked ||
                bench.Inventory.TakeLocked) return TextCommandResult.Error("Unavailable tool bench");
            int index=op=="withhold" ? 0 : 2;
            var from=bench.Inventory[index];
            var to=bench.Inventory[2-index];
            if (!to.Empty || from.Itemstack?.Collectible.Code.ToString()!="game:hammer-copper" ||
                from.StackSize!=1 || from.TryPutInto(w,to,1)!=1)
                return TextCommandResult.Error("Check hammer location");
            w.BlockAccessor.GetBlockEntity(benchPos).MarkDirty(true);
            return TextCommandResult.Success("Bench slot "+(2-index));
        }
        if (op=="restock")
        {
            BlockPos[] spots={new BlockPos(512048,4,512024,0),new BlockPos(512050,4,512032,0),new BlockPos(512047,4,512030,0)};
            var invs=new IInventory[3];
            for (int i=0;i<3;i++)
            {
                if(w.Claims.TestAccess(player,spots[i],EnumBlockAccessFlags.Use)!=EnumWorldAccessResponse.Granted ||
                   w.BlockAccessor.GetBlockEntity(spots[i]) is not IBlockEntityContainer c ||
                   c.Inventory.HasOpened(player) || c.Inventory.PutLocked || c.Inventory.TakeLocked)
                    return TextCommandResult.Error("Check stock access");
                invs[i]=c.Inventory;
            }
            var stock=invs[0];
            var bench=invs[1];
            var fuel=invs[2][0];
            if(stock.Count!=16 || bench.Count!=16 || !bench[1].Empty || bench[0].Itemstack?.Collectible.Code.ToString()!="game:hammer-copper" ||
                (!fuel.Empty && fuel.Itemstack.Collectible.Code.ToString()!="game:charcoal"))
                return TextCommandResult.Error("Check supplies");
            // Preserve the previous shift's surplus. Never overwrite or supply from that reserve.
            int bank=stock.Count;
            for (int i=0;i<stock.Count;i++)
            {
                if (stock[i].Empty)
                {
                    if (i>=6 && bank==stock.Count) bank=i;
                }
                else if (i<6 || stock[i].Itemstack.Collectible.Code.ToString()!="game:charcoal")
                    return TextCommandResult.Error("Already supplied");
            }
            int spare=fuel.StackSize;
            if (spare>0 && (bank==stock.Count || fuel.TryPutInto(w,stock[bank],spare)!=spare))
                return TextCommandResult.Error("Cannot bank spare charcoal");
            stock[0].Itemstack=new ItemStack(w.GetItem(new AssetLocation("game:firewood")),1);
            stock[1].Itemstack=new ItemStack(w.GetItem(new AssetLocation("game:charcoal")),10);
            stock[2].Itemstack=new ItemStack(w.GetItem(new AssetLocation("game:nugget-nativecopper")),20);
            bench[1].Itemstack=new ItemStack(w.GetItem(new AssetLocation("game:stick")),1);
            foreach(var p in spots) w.BlockAccessor.GetBlockEntity(p).MarkDirty(true);
            return TextCommandResult.Success("Fresh timber, charcoal, copper and handle");
        }
"""
STATION_TRIALS=("clean","still","resumed","floor","cargo")
continuing=False

def reopen_pid(label=None):
    if (label or continuing)=="cargo" and (h.OUT/"carrier355-reopen.json").exists():
        return load("carrier355-reopen")["process"]
    # The outfit regression has a second explicit save/load and its own process receipt.
    return load("attire-reopen" if (h.OUT/"attire-reopen.json").exists() else "oak-reopen")["process"]


def guard(reopened=False):
    reopened=reopened or continuing
    name,root,_=world.context()
    current=h.api("status")
    assert name==current["world"]==load("fixture")["world"]
    assert current["process"]==(reopen_pid() if reopened else load("initial")["process"])
    if reopened:
        assert current["process"]!=load("initial")["process"]
    view=h.api("viewport")
    base=load("input-baseline") if not reopened and (h.OUT/"input-baseline.json").exists() else dict(captures=0,pointerMoves=0)
    assert view["mode"]=="free" and not view["mouseGrabbed"]
    assert all(view[k]==base[k] for k in ("captures","pointerMoves"))
    return root

def aim(point,stand):
    guard()
    h.api("teleport",dict(zip("xyz",stand)))
    time.sleep(.8)
    h.api("look",dict(zip("xyz",point)))
    time.sleep(.7)

def village():
    guard()
    cells,ports=nav.layout()
    assert pos(50,27) in ports
    stone=cells[pos(50,27)[0],3,pos(50,27)[2]]
    assert "granite" in stone
    for x in range(46,53):
        for z in range(28,35):
            at=(512000+x,3,512000+z)
            if "planks" in cells[at]: cells[at]=stone
    raw="\n".join(f"{x},{y},{z},{code}" for (x,y,z),code in sorted(cells.items(),key=lambda t:t[0][1]))
    rows=[(48,24,"chest-south","firewood:1 charcoal:10 nugget-nativecopper:20 firestarter:1 tongs:1 crucible-blue-fired:1"),
          (47,30,"firepit-cold",""),(47,31,"ingotmold-blue-fired",""),(47,32,"forge",""),
          (49,32,"anvil-copper",""),(50,32,"chest-north","hammer-copper:1 stick:1"),(51,28,"chest-west","")]
    save("site",rows)
    plan=[]
    for x,z,code,stock in rows:
        a,b,c=pos(x,z)
        assert (a,b,c) not in cells and (a,b+1,c) not in cells
        plan.append(f'(new BlockPos({a},{b},{c},0),"game:{code}","{cells[a,3,c]}","{stock}"),')
    equip=trades.EQUIP.replace("@ROWS@","\n".join(plan)).replace(
        "var item=w.GetItem(new AssetLocation(\"game\",pair[0]));",
        "CollectibleObject item=(CollectibleObject)w.GetItem(new AssetLocation(\"game\",pair[0])) ?? w.GetBlock(new AssetLocation(\"game\",pair[0]));")
    door=doors.FIXTURE.replace("@EQUIP@",equip).replace("512048,4,512010","512050,4,512027")
    key='        if (op=="survey"'
    assert door.count(key)==1
    door=door.replace(key,RESTOCK+key)
    layout=nav.FIXTURE.replace("@DATA@",base64.b64encode(raw.encode()).decode())
    src=layout.replace("public class NavFixture","using Vintagestory.GameContent;\npublic class NavFixture")+"\npublic sealed class TradeFixture"+door.split("public sealed class TradeFixture",1)[1]
    result=join("SmithFixture",src)
    assert result.get("joined") and not result["engineRelaunched"],h.api("failures")
    command("testplot","Player clear")
    command("testlayout","differences 0")
    time.sleep(1)
    command("testdoor survey","Ready 7")
    command("testdoor equip","Equipped 7")
    aim((512050.5,4.3,512027.5),(512050.5,4,512025.5))
    command("testdoor place","Door closed")
    command("testdoor inspect","Door closed")
    command("time calendarspeedmul 1","")
    photo("workshop")

def bind():
    path=guard()/"Villagers"
    shutil.copytree(MOD/"Villagers",path)
    result=h.editor("open",{"mod":str(path)})
    save("join",result)
    assert result["joined"] and not result["engineRelaunched"],str(result)[:900]
    guard()

def employ():
    guard()
    command("time set 10","")
    command("time calendarspeedmul 0.1","")
    aim((512052.5,3.75,512034.5),(512051.5,4,512032.5))
    assert not h.api("entities?code=villagersample:resident-bera")["server"]
    actor=tool("vs_spawn_entity",code="villagersample:resident-bera",x=512050.5,y=4.1,z=512030.5)
    time.sleep(1)
    bera=read("bera")[0]
    save("bera",bera)
    assert actor["id"]==bera["id"] and bera["watched"]["village:trade"]=="Smith"
    command("villagepact found Oak","Founded Oak.")
    command("villagepact bed","Selected bed")
    hire()

def hire():
    guard()
    bera=read("bera")[0]
    result=h.api("command",dict(text=f"/villagepact offer {bera['id']} smith",wait_ms=750))
    attempt=1
    while (h.OUT/("offer"+("" if attempt==1 else str(attempt))+".json")).exists():
        attempt+=1
    suffix="" if attempt==1 else str(attempt)
    save("offer"+suffix,result)
    print(result["replies"])
    ticket=next(re.search(r"Considering ([a-f0-9]{32})",r["text"])[1] for r in result["replies"] if r["type"]=="CommandSuccess")
    time.sleep(1)
    command("villagepact review "+ticket,"Smithing in exchange for lodging")
    command("villagepact confirm "+ticket,"Joined Oak.")
    command("villagepact roster","population 1")
    aim((bera["x"],5.35,bera["z"]),(512051.5,4,512032.5))
    photo("hired"+suffix)

def inspect_stations():
    return {code:nav.block(pos(x,z))["server"] for x,z,code,_ in load("site")}

def hammer_command(start):
    last=start["watched"].get("village:smithOrder","")
    return f"villagepact hammer {start['id']}" + (" "+last if last else "")

def hammer_state(reopened=False):
    guard(reopened)
    worker,mirror=read("bera")
    w=worker["watched"]
    assert w["village:identity"]==load("bera")["watched"]["village:identity"]
    for k in ("identity","smithOrder","orders","blows","result","job"):
        assert w["village:"+k]==mirror["watched"]["village:"+k]
    assert w["village:job"]=="done" and w["village:result"]=="deposit completed"
    assert w["village:blows"]=="38" and w["village:unsettled"]==""
    n=int(w["village:orders"])
    inventory={}
    for key,x,z in (("yard",48,24),("bench",50,32),("store",51,28)):
        x,y,z=pos(x,z)
        result=tool("vs_get_block",x=x,y=y,z=z,condition_world=world.context()[0])
        slots=result["server"]["inventory"]["slots"]
        assert [{k:v for k,v in s.items() if k!="condition"} for s in slots]==result["inventory"]["slots"]
        inventory[key]=[s for s in slots if s["count"]]
    assert len(inventory["bench"])==1 and len(inventory["store"])==n
    for key in ("bench","store"):
        for slot in inventory[key]:
            assert slot["code"]=="game:hammer-copper" and slot["count"]==1
            assert slot["condition"]==dict(nominal=500,remaining=500-(38*n if key=="bench" else 0),explicitWear=key=="bench")
    return dict(actor=worker["id"],watched=w,pack=worker["villagerInventory"],inventory=inventory,
                viewport=h.api("viewport"),process=h.api("status")["process"])

def refuse_duplicates():
    before=hammer_state()
    assert not any(s["index"]==0 for s in before["inventory"]["yard"])
    start=read("bera")[0]
    base=f"villagepact hammer {start['id']}"
    first="unattended" if (h.OUT/"unattended-end.json").exists() else "order"
    old=load(first+"-end")["watched"]["village:smithOrder"]
    assert old!=before["watched"]["village:smithOrder"]
    for text,error in ((base,"Order already recorded"),(base+" "+old,"Order already recorded"),
                       (base+" invalid","Order already recorded"),(hammer_command(start),"Missing firewood")):
        command(text,error,True)
        assert hammer_state()==before
    save("smith-order-guard",before)
    print("PASS no replay, no missing-stock dispatch, unchanged wear and deliveries")

def idle_stations():
    stations=inspect_stations()
    # The engine updates this clock even when the forge is empty and cold.
    data=stations["forge"]["blockEntityData"]
    assert data["burning"]=="0" and data["partialFuelConsumed"]=="0"
    data.pop("lastTickTotalHours")
    return stations


def unattended():
    guard()
    worker=read("bera")[0]
    assert not worker["watched"].get("village:smithOrder")
    assert not (h.OUT/"unattended").exists()
    command("testdoor withhold","Bench slot 2")
    before=idle_stations()
    command(hammer_command(worker),"Missing hammer-copper",True)
    assert idle_stations()==before
    assert read("bera")[0]==worker
    save("missing-tool-refusal",dict(stations=before,resident=worker))
    command("testdoor replace","Bench slot 0")
    run("unattended",fixed=True)


def clean_shift(label="clean"):
    previous=hammer_state()
    prior={"clean":"unattended-tools","still":"clean-tools","resumed":"after-reopen","floor":"resumed-tools","cargo":"floor-tools"}[label]
    if label=="resumed" and (h.OUT/"attire-state.json").exists(): prior="attire-state"
    expected=load(prior)
    if label=="cargo" and (h.OUT/"carrier355-reopen.json").exists():
        before=load("carrier355-before")
        assert all(before[k]==expected[k] for k in ("actor","process","watched","inventory","pack"))
        assert previous["process"]!=before["process"]
        assert all(previous[k]==before[k] for k in ("actor","watched","inventory","pack"))
    elif label in ("floor","cargo"):
        # A photo of the delivery chest can change the observer between orders.
        assert all(previous[k]==expected[k] for k in ("actor","process","watched","inventory","pack"))
    else:
        assert previous==expected
    assert (h.OUT/"unattended-replay.json").exists()
    assert not (h.OUT/label).exists()
    reserve=previous["inventory"]["yard"]
    spare=nav.block(pos(47,30))["server"]["inventory"]["slots"][0]["count"]
    # Bank spare fuel between shifts. The active piece burns out naturally.
    assert all(s["index"]>=6 and s["code"]=="game:charcoal" for s in reserve)
    command("testdoor restock","Fresh timber")
    slots=nav.block(pos(48,24))["server"]["inventory"]["slots"]
    assert sum(s["count"] for s in slots[6:])==spare+sum(s["count"] for s in reserve)
    limit=time.monotonic()+200
    while float(nav.block(pos(47,30))["server"]["blockEntityData"]["fuelBurnTime"])>0:
        guard()
        assert time.monotonic()<limit,"Hearth still burning"
        time.sleep(1)
    next_day()
    run(label,fixed=True)


def run(label="order",fixed=False):
    guard()
    start=read("bera")[0]
    assert start["watched"]["village:trade"]=="Smith"
    folder=h.OUT/label
    folder.mkdir()
    command("time calendarspeedmul 1","")
    if fixed:
        # After delivery the smith waits beside storage. Stand clear of repulsion.
        stand=(512051.5,4,512029.4) if label=="unattended" else (512052.35,4,512030.55)
        aim((512048.5,4.85,512031.3),stand)
    save(label+"-before",inspect_stations())
    save(label+"-initial",dict(door=nav.block(pos(50,27))["server"],status=h.api("status"),view=h.api("viewport"),resident=start))
    if not fixed:
        aim((512050.5,4.8,512028.5),(512052.4,4,512030.6))
    command(hammer_command(start),"Copper hammer ordered.")
    record(label,fixed)


def record(label,fixed=False):
    begin=time.monotonic()
    last=scene=None
    frames=[]
    faster=False
    replay=None
    while time.monotonic()-begin<340:
        guard()
        s,c=read("bera")
        w=s["watched"]
        x,y,z=[s[k] for k in "xyz"]
        state=w.get("village:activity","")
        t=time.monotonic()-begin
        if label=="unattended" and not replay and state.startswith("Smelting") and t>22:
            ticket=w["village:smithOrder"]
            assert ticket and w["village:job"]=="smith"
            command(f"villagepact hammer {s['id']}","Order already recorded",True)
            command(hammer_command(s),"Smith unavailable",True)
            assert read("bera")[0]["watched"]["village:smithOrder"]==ticket
            replay=ticket
            save(label+"-replay",dict(at=t,ticket=ticket,activity=state))
        if state!=last:
            print(round(t,1),round(x-512000,1),round(z-512000,1),state,w.get("village:smithProblem",""),flush=True)
            last=state
        view="outside" if z<512027.4 else "door" if z<512029 or "yard" in state else "inside"
        if not fixed and view!=scene:
            location={"outside":(512052.5,4,512024.5),"door":(512052.4,4,512030.6),
                      "inside":(512051.4,4,512029.6)}[view]
            h.api("teleport",dict(zip("xyz",location)))
            scene=view
        if not fixed: h.api("look",dict(x=x,y=y+.83,z=z))
        if not fixed and state.startswith("Cooling") and not faster:
            command("time calendarspeedmul 4","")
            faster=True
        if faster and ("Taking" in state or "forge" in state or "Lighting charcoal" in state):
            command("time calendarspeedmul 1","")
            faster=False
        frame=f"{label}/{len(frames):04}"
        photo(frame)
        frames.append(dict(at=round(t,2),frame=frame,server=s,client=c,door=nav.block(pos(50,27))["server"]))
        if label in STATION_TRIALS:
            frames[-1]["view"]=h.api("viewport")
            site={"smelt":(47,30),"cast":(47,31),"heat":(47,32),"shape":(49,32)}.get(w.get("village:decision"))
            if site: frames[-1]["station"]=nav.block(pos(*site))
        if len(frames)%10==1: save(label+"-latest",s)
        if w.get("village:job")=="blocked" or w.get("village:result")=="deposit completed": break
        if state.startswith(("Smelting","Heating","Cooling")):
            time.sleep(.35)
    save(label+"-frames",frames)
    save(label+"-after",inspect_stations())
    save(label+"-end",read("bera")[0])
    save(label+"-final",dict(status=h.api("status"),view=h.api("viewport"),resident=read("bera")[1]))
    guard()
    command("time calendarspeedmul 0.01","")
    command("testdoor inspect","Door closed")
    assert read("bera")[0]["watched"].get("village:result")=="deposit completed"
    verify(label)
    save(label+"-tools",hammer_state())
    if fixed:
        if label=="unattended":
            assert replay and replay==load(label+"-end")["watched"]["village:smithOrder"]
        assert load(label+"-initial")["view"]==load(label+"-final")["view"]
        if label in STATION_TRIALS:
            view=load(label+"-initial")["view"]
            assert all(f["view"]==view for f in frames)
        print("PASS fixed observer and normal calendar throughout production")

def verify_metal(frames):
    # Native station observations come from the editor, independently of the NPC status line.
    def samples(stage):
        return [f["station"] for f in frames if "station" in f and
                f["server"]["watched"]["village:decision"]==stage]
    def loaded(r,stock):
        server=r["server"]
        return server["inventory"]==r["inventory"] and all(
            any(x["code"]=="game:"+code and x["count"]==n for x in server["inventory"]["slots"])
            for code,n in stock.items())
    assert any(loaded(r,{"crucible-blue-fired":1,"nugget-nativecopper":20}) and
               float(r["server"]["blockEntityData"]["fuelBurnTime"])>0 for r in samples("smelt"))
    assert any(r["server"]["blockEntityData"]["fillLevelLeft"]=="100" for r in samples("cast"))
    assert any(loaded(r,{"ingot-copper":1}) and r["server"]["blockEntityData"]["burning"]=="1"
               for r in samples("heat"))
    work=[r["server"]["blockEntityData"] for r in samples("shape")]
    shapes={r["voxels"] for r in work if int(r["selectedRecipeId"])>=0}
    assert len(shapes)>=20,"Insufficient distinct anvil shapes"
    print("Native firepit, mold, forge and",len(shapes),"anvil shapes observed")


def verify(label):
    frames=load(label+"-frames")
    initial=load(label+"-before")
    final=load(label+"-after")
    actor=load(label+"-end")
    identity=load("bera")["watched"]["village:identity"]
    assert all(p["watched"]["village:identity"]==identity and p["watched"]["village:trade"]=="Smith"
               for f in frames for p in (f["server"],f["client"]))
    def counts(box,code):
        return sum(i["count"] for i in box["inventory"]["slots"] if i["code"]=="game:"+code)
    for code,n in (("firewood",1),("nugget-nativecopper",20),("charcoal",10)):
        assert counts(initial["chest-south"],code)-counts(final["chest-south"],code)==n
    for state in (initial,final):
        assert counts(state["chest-north"],"hammer-copper")==1
    assert counts(initial["chest-north"],"stick")==1 and counts(final["chest-north"],"stick")==0
    hammers=counts(final["chest-west"],"hammer-copper")
    assert hammers==1+counts(initial["chest-west"],"hammer-copper")
    assert actor["watched"]["village:result"]=="deposit completed" and actor["watched"]["village:blows"]=="38"
    assert actor["watched"]["village:unsettled"]=="" and int(actor["watched"]["village:orders"])==hammers
    def carried(r,code):
        return any(i["code"]=="game:"+code for i in r["server"]["villagerInventory"]["slots"])
    assert any(r["server"]["z"]<512027 and carried(r,"firewood") and carried(r,"nugget-nativecopper") for r in frames)
    assert any(r["server"]["z"]>=512028 and carried(r,"firewood") for r in frames)
    assert any(carried(r,"hammerhead-copper") for r in frames)
    observed=[]
    if (h.OUT/(label+"-initial.json")).exists():
        start=load(label+"-initial")
        if "door" in start:
            assert start["door"]["blockEntityData"]["opened"]=="False"
            observed.append(False)
    for row in frames:
        opened=row["door"]["blockEntityData"]["opened"]=="True"
        if not observed or opened!=observed[-1]: observed.append(opened)
    # A close starting position can put the first open event inside the command
    # response delay. Require server evidence for the original state and both
    # complete crossings, bound to the recorded smelt token and the two walks.
    if not (h.OUT/(label+"-receipts.json")).exists():
        lines=(Path(os.environ["APPDATA"])/"VintagestoryData/Logs/server-main.log").read_text(encoding="utf8",errors="replace").splitlines()
        token=next(f["server"]["watched"]["village:unsettled"] for f in frames
                   if f["server"]["watched"].get("village:activity","").startswith("Smelting"))
        records=[s.split("] ",1)[-1] for s in lines if "Village Society Sim receipt " in s or "Village passage " in s]
        smelt=next(i for i,s in enumerate(records) if token+" smelt completed" in s)
        save(label+"-receipts",records[smelt-7:smelt+13])
    records=load(label+"-receipts")
    verbs="walk gather walk smelt walk cast walk equip walk heat walk shape walk haft walk deposit".split()
    steps=[s.split() for s in records if "Village Society Sim receipt " in s]
    assert [s[-2] for s in steps]==verbs and all(s[-1]=="completed" for s in steps)
    assert len({s[-3] for s in steps})==16
    assert any(f["server"]["watched"].get("village:unsettled")==steps[3][-3] for f in frames)
    for j in (0,2):
        passage=[s for s in records if "Village passage "+steps[j][-3]+" " in s]
        assert len(passage)==2 and "entry at 512050, 4, 512027" in passage[0] and "exit at 512050, 4, 512027" in passage[1]
        assert passage[0].endswith("open True, originally open False") and passage[1].endswith("open False, originally open False")
    assert observed in ([False,True,False,True,False],[True,False,True,False]),observed
    if (h.OUT/(label+"-initial.json")).exists():
        a,b=[load(label+"-"+s) for s in ("initial","final")]
        assert a["status"]["world"]==b["status"]["world"]==load("initial")["world"]
        pid=reopen_pid(label) if label in ("resumed","floor","cargo") else load("initial")["process"]
        assert a["status"]["process"]==b["status"]["process"]==pid
        assert a["status"]["live"]["generation"]==b["status"]["live"]["generation"]
        assert all(a["view"][k]==b["view"][k] for k in ("captures","pointerMoves","mouseGrabbed"))
        assert b["resident"]["watched"]["village:result"]=="deposit completed"
    if label in STATION_TRIALS: verify_metal(frames)
    print(label,"verified",len(frames),"frames, two door cycles, 38 blows,",hammers,"stored")

def check_reopened():
    expected=load("before-reopen")
    current=hammer_state(True)
    save("after-reopen",current)
    assert current["process"]!=expected["process"]
    for k in ("actor","inventory","pack"):
        assert current[k]==expected[k],k
    for key in ("identity","trade","name","orders","blows","smithOrder","job","result","unsettled"):
        assert current["watched"].get("village:"+key)==expected["watched"].get("village:"+key),key
    assert nav.block(pos(50,27))["server"]["blockEntityData"]["opened"]=="False"
    assert not h.api("compile").get("recoveryBlocked")
    assert not h.api("failures")["failures"]
    print("PASS saved identity, order, pack, workshop tool, finished products and door",current["process"])

def reopen():
    before=hammer_state()
    assert before==load("smith-order-guard")
    folder=home/"oak-before-reopen"
    folder.mkdir()
    save("before-reopen",before)
    _,root,path=world.context()
    world.stop()
    shutil.copy2(path,folder/path.name)
    shutil.copytree(root/"Villagers",folder/"Villagers")
    shutil.copytree(home/"actions",folder/"actions")
    shutil.copytree(home/"engine",folder/"engine")
    pid=world.play()
    assert pid!=before["process"]
    save("oak-reopen",dict(process=pid))
    time.sleep(2)
    check_reopened()

def verify_cargo(frames,end,final,deposit):
    # Two sequential readings may straddle one physical change. Never present a
    # different or missing mirror as a match. Require consecutive matching samples.
    stages=[("return",0,"firewood",1),("charge",1,"charcoal",4),("ingot",2,"ingot-copper",1),
            ("borrowed",0,"hammer-copper",1),("head",2,"hammerhead-copper",1),
            ("finished",2,"hammer-copper",1)]
    expected=frames[0]["server"]
    tag=expected["watched"]["village:identity"]
    order=expected["watched"]["village:smithOrder"]
    assert tag and order and deposit
    def same_worker(actor):
        assert actor["id"]==expected["id"] and actor["code"]==expected["code"]
        assert actor["watched"]["village:identity"]==tag
        assert actor["watched"]["village:smithOrder"]==order
    reached=[]
    streak=lag=0
    for row in frames:
        a,b=row["server"],row["client"]
        same_worker(a)
        same_worker(b)
        inv=a["villagerInventory"]
        assert inv and inv["size"]==len(inv["slots"])==6
        assert b["villagerInventory"] is not None,"Client carrier unavailable"
        if inv!=b["villagerInventory"]:
            lag+=1
            streak=0
            continue
        if len(reached)==len(stages): continue
        name,index,code,count=stages[len(reached)]
        item=inv["slots"][index]
        match=item==dict(index=index,code="game:"+code,count=count)
        if name=="return":
            match=match and inv["slots"][1:3]==[dict(index=1,code="game:charcoal",count=10),
                                                dict(index=2,code="game:nugget-nativecopper",count=20)]
        streak=streak+1 if match else 0
        if streak==2:
            reached.append((name,row["frame"]))
            streak=0
    assert len(reached)==len(stages),("Missing matched stage",stages[len(reached)][0],lag)
    # The last picture can show a pending client receipt for this very deposit.
    # Require the subsequent native reads captured by record() before any command.
    assert a["villagerInventory"]==b["villagerInventory"]==expected["villagerInventory"]
    assert frames[-1]["view"]==final["view"]
    w=b["watched"]
    assert (w["village:result"],w["village:unsettled"]) in (
        ("deposit completed",""),("walk completed",deposit))
    for actor in (a,end,final["resident"]):
        same_worker(actor)
        assert actor["villagerInventory"]==expected["villagerInventory"]
        w=actor["watched"]
        assert w["village:job"]=="done" and w["village:result"]=="deposit completed"
        assert w["village:unsettled"]==""
    print("PASS paired cargo",reached,"different snapshots",lag,"of",len(frames))


def review_cargo():
    # Require the original receipts before verify() can consult a newer game log.
    receipt=load("cargo-receipts")[-1].split()
    assert receipt[-2:]==["deposit","completed"]
    initial=load("cargo-initial")
    frames=load("cargo-frames")
    assert all(r["view"]==initial["view"] for r in frames)
    verify("cargo")
    verify_floor(frames)
    verify_cargo(frames,load("cargo-end"),load("cargo-final"),receipt[-3])
    tools=load("cargo-tools")
    assert tools["process"]==initial["status"]["process"]
    assert tools["actor"]==frames[0]["server"]["id"]
    assert tools["watched"]["village:smithOrder"]==frames[0]["server"]["watched"]["village:smithOrder"]
    assert tools["pack"]==frames[0]["server"]["villagerInventory"]
    for place,n,remaining in (("store",6,500),("bench",1,272)):
        items=tools["inventory"][place]
        assert len(items)==n and len({i["index"] for i in items})==n
        for i in items:
            assert i["code"]=="game:hammer-copper" and i["count"]==1
            assert i["condition"]==dict(nominal=500,remaining=remaining,explicitWear=place=="bench")
    print("Six full hammers stored and borrowed hammer returned at 272/500")


def verify_floor(frames):
    # Check both the operation stance and transit across the equipment row.
    for stage in ("heat","shape","haft"):
        observations=[r["server"] for r in frames if r["server"]["watched"].get("village:decision")==stage]
        assert observations and all(abs(s["y"]-4)<.05 for s in observations),stage
    assert all(abs(r["server"]["y"]-4)<.05 for r in frames
               if 512047<=r["server"]["x"]<=512051 and 512031<=r["server"]["z"]<=512033)
    print("PASS level floor at forge, anvil and bench")


def verify_resumed(label="resumed"):
    guard(True)
    frames=load(label+"-frames")
    view=load(label+"-initial")["view"]
    assert all(r["view"]==view for r in frames)
    work=[r for r in frames if r["server"]["watched"].get("village:decision")=="shape"
          and 0<int(r["server"]["watched"].get("village:blows","0"))<38]
    assert work
    for row in work:
        slots=row["server"]["villagerInventory"]["slots"]
        assert slots[0]["code"]=="game:hammer-copper" and slots[3]["code"]=="game:firestarter"
        assert any(name.startswith("villagerinv (") for name in row["client"]["behaviors"])
    log=Path(os.environ["APPDATA"])/"VintagestoryData/Logs/client-main.log"
    check_attachment_log(log.read_text(encoding="utf8",errors="replace"))
    print("Inspect the held hammer and outfit in",work[len(work)//2]["frame"]+".png")


def check_attachment_log(text):
    assert "game:item/tool/firestarter" not in " ".join(
        line for line in text.splitlines() if "Step parented shape" in line),"Firestarter attached as clothing"


def resume(label="resumed"):
    global continuing
    assert not continuing and (h.OUT/"after-reopen.json").exists()
    continuing=label
    try:
        current=hammer_state(True)
        first=load({"floor":"resumed-tools","resumed":"after-reopen","cargo":"floor-tools"}[label])
        for key in ("actor","watched","pack","inventory"):
            assert current[key]==first[key]
        if label=="cargo":
            assert read("bera")[1]["villagerInventory"]==current["pack"],"Need a synchronized native pack"
        clean_shift(label)
        verify_resumed(label)
        if label=="floor": verify_floor(load("floor-frames"))
        if label=="cargo": review_cargo()
    finally:
        continuing=False


def next_day():
    guard()
    assert read("bera")[0]["watched"]["village:result"]=="deposit completed"
    assert float(nav.block(pos(47,30))["server"]["blockEntityData"]["fuelBurnTime"])<=0
    command("time add 18 hours","")
    time.sleep(1)
    aim((512052.5,3.75,512034.5),(512051.5,4,512032.5))
    command("villagepact bed","Selected bed")
    hire()

if __name__=="__main__":
    assert __debug__ and re.fullmatch("smith23-[a-z0-9]+",sys.argv[1]) and home.name==sys.argv[1]
    world.select("run/paired/"+sys.argv[1])
    commands={
        "start":condition.start, "village":village, "bind":bind, "employ":employ,
        "hire":hire, "run":run, "next":next_day, "repeat":lambda:run("repeat"),
        "guard":refuse_duplicates, "reopen":reopen, "check":check_reopened,
        "unattended":unattended, "clean":clean_shift, "still":lambda:clean_shift("still"),
        "review-cargo":review_cargo,
        "resume":resume, "floor":lambda:resume("floor"), "cargo":lambda:resume("cargo"),
    }
    if "review-cargo" in sys.argv[2:] and sys.argv[2:]!=["review-cargo"]:
        raise SystemExit("Run review-cargo alone")
    assert all(op in commands for op in sys.argv[2:])
    for op in sys.argv[2:]:
        commands[op]()

"""Shared Oak. Run only from vs-live with the game lock and an isolated engine copy."""
import base64
import json
import re
import sys
import time
import shutil
import in_game_smith as smith
from in_game_smith import (guard, aim, command, join, read, photo, tool, h, world, load, save,
                           pos, nav, home, doors, trades, condition, MOD)
import in_game_cooking as kitchen
import in_game_arborist as forest
import in_game_potter as pottery
import in_game_glass as glass
from in_game_overnight import clock


def at(x,z,y=4):
    return 512000+x,y,512000+z


# (trade, spawn, bed head, bed viewpoint, destination). Do not reuse a chest or bed.
crew={
    "bera": ("smith",at(50.5,30.5,4.1),pos(52,34),at(51.5,32.5),pos(51,28)),
    "ivo": ("arborist",at(64.5,18.5,4.1),pos(75,19),forest.BED_STAND,pos(63,17)),
    "tala": ("potter",pottery.TALA_SPAWN,pos(59,33),pottery.BED_STAND,pos(61,28)),
    "enno": ("glass",glass.ENNO_SPAWN,pos(75,34),at(74.5,32.5),glass.STORE_CHEST),
    "pia": ("cook",kitchen.PIA_SPAWN,pos(49,9),at(49.5,7.5),kitchen.COOK_STORE),
    "otto": ("baker",kitchen.OTTO_SPAWN,pos(52,5),kitchen.BED_1_STAND,kitchen.BAKER_STORE),
}


def fixture():
    cells,ports=nav.layout()
    assert pos(50,27) in ports
    stone=cells[at(50,27,3)]
    assert "granite" in stone
    for x in range(46,53):
        for z in range(28,35):
            floor=at(x,z,3)
            if "planks" in cells[floor]:
                cells[floor]=stone
    for x,z,dx,dz,side in ((49,9,-1,0,"west"),(75,34,0,-1,"north")):
        for part,site in (("head",pos(x,z)),("feet",pos(x+dx,z+dz))):
            assert site not in cells
            cells[site]="game:bed-wood-"+part+"-"+side
    for x in range(58,61):
        cells[at(x,24,3)]=stone
        if x!=60:
            cells[pos(x,24)]=stone
    pottery.kiln_shelter(cells,stone,open_roof=True)
    # Ceiling and wall lights make nighttime occupation visible. They don't
    # displace any walkable cell, station or sleep surface.
    for x,z,y in [(52,34,7),(75,19,7),(59,33,6),(75,34,7),(49,9,7),(52,5,7),
                  (47,27,6),(59,29,6),(51,8,6),(45,30,6),(74,32,6)]:
        cells[at(x,z,y)]="game:paperlantern-on"
    raw="\n".join(f"{x},{y},{z},{code}" for (x,y,z),code in sorted(cells.items(),key=lambda t:t[0][1]))
    rows=[(48,24,"chest-south","firewood:1 charcoal:10 nugget-nativecopper:20 firestarter:1 tongs:1 crucible-blue-fired:1"),
          (47,30,"firepit-cold",""),(47,31,"ingotmold-blue-fired",""),(47,32,"forge",""),
          (49,32,"anvil-copper",""),(50,32,"chest-north","hammer-copper:1 stick:1"),(51,28,"chest-west",""),
          (63,17,"chest-west",""),(61,28,"chest-east","")]
    for role,x,z,code,stock in trades.SITES+kitchen.EXTRA_STATIONS:
        if role in ("smith","mill","nursery"):
            continue
        if role=="glass" and code=="chest-south":
            x=70
        rows.append((x,z,code,stock))
    for _,spawn,_,_,_ in crew.values():
        cell=tuple(map(int,spawn))
        assert cell not in cells and cell not in {pos(x,z) for x,z,_,_ in rows}
    plan=[]
    for x,z,code,stock in rows:
        a,b,c=pos(x,z)
        assert (a,b,c) not in cells and (a,b+1,c) not in cells
        plan.append(f'(new BlockPos({a},{b},{c},0),"game:{code}","{cells[a,3,c]}","{stock}"),')
        if code.startswith("bloomerybase"):
            plan.append(f'(new BlockPos({a},5,{c},0),"game:bloomerychimney","game:{code}",""),')
    equip=trades.EQUIP.replace("@ROWS@","\n".join(plan)).replace(
        'var item=w.GetItem(new AssetLocation("game",pair[0]));',
        'CollectibleObject item=(CollectibleObject)w.GetItem(new AssetLocation("game",pair[0])) ?? w.GetBlock(new AssetLocation("game",pair[0]));')
    door=doors.FIXTURE.replace("@EQUIP@",equip).replace("512048,4,512010","512050,4,512027")
    # Keep one native combustible fence for the denial check before dispatch.
    fence=cells[pos(60,24)]
    assert "woodenfence" in fence
    branch='        if (op=="survey"'
    assert door.count(branch)==1
    door=door.replace(branch,'''        if (op=="shelter")
        {
            var cap=new BlockPos(512060,7,512026,0);
            var rock=w.GetBlock(new AssetLocation("@STONE@"));
            if (rock==null || w.BlockAccessor.GetBlock(cap).Id!=0 ||
                w.BlockAccessor.GetRainMapHeightAt(cap.X,cap.Z)>4 ||
                w.Claims.TestAccess(player,cap,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted ||
                w.BlockAccessor.GetBlock(cap.DownCopy(4)).Id!=0)
                return TextCommandResult.Error("Expected open roof and empty pit");
            w.BlockAccessor.SetBlock(rock.Id,cap);
            return TextCommandResult.Success("Stone roof finished");
        }
        if (op=="sheltercheck")
        {
            var height=w.BlockAccessor.GetRainMapHeightAt(512060,512026);
            if (height<=4) return TextCommandResult.Error("Rain can reach flame");
            return TextCommandResult.Success("Sheltered flame below height "+height);
        }
        if (op=="surround")
        {
            var p=new BlockPos(512060,4,512024,0);
            var stone=w.GetBlock(new AssetLocation("@STONE@"));
            if (!w.Config.GetBool("allowFireSpread",false) || stone==null ||
                w.BlockAccessor.GetBlock(p).Code.ToString() is not ("@FENCE@" or "game:woodenfence-aged-w-free") ||
                w.Claims.TestAccess(player,p,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted ||
                w.BlockAccessor.GetBlock(new BlockPos(512060,3,512026,0)).Id!=0)
                return TextCommandResult.Error("Expected original fence, empty pit and active fire spread");
            w.BlockAccessor.SetBlock(stone.Id,p);
            return TextCommandResult.Success("Stone surround with fire spread enabled");
        }
'''.replace("@STONE@",stone).replace("@FENCE@",fence)+branch)
    key='        api.ChatCommands.Create("testdoor")'
    assert door.count(key)==1
    for label in ("Cook","Potter","Arborist"):
        arg=', "1"' if label=="Arborist" else ""
        door=door.replace(key,f'''        api.ChatCommands.Create("{label.lower()}fix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
            .WithArgs(api.ChatCommands.Parsers.Word("op"))
            .HandleWith(args => {label}Op(api,args.Caller.Player,(string)args[0]{arg}));
'''+key)
    marker="public sealed class TradeFixture : ModSystem\n{"
    door=door.replace(marker,marker+"\n"+kitchen.COOK_HELPER+pottery.POTTER_HELPER+forest.ARBORIST_HELPER)
    layout=nav.FIXTURE.replace("@DATA@",base64.b64encode(raw.encode()).decode())
    src=layout.replace("public class NavFixture","using Vintagestory.GameContent;\npublic class NavFixture")+"\npublic sealed class TradeFixture"+door.split("public sealed class TradeFixture",1)[1]
    return src,rows,len(plan)


def village():
    guard()
    src,rows,count=fixture()
    save("site",rows)
    result=join("OakFixture",src)
    assert result.get("joined") and not result["engineRelaunched"],str(result)[:750]
    command("testplot","Player clear")
    command("testlayout","differences 0")
    time.sleep(1)
    command("testdoor survey",f"Ready {count}")
    command("testdoor equip",f"Equipped {count}")
    aim(at(50.5,27.5,4.3),at(50.5,25.5))
    command("testdoor place","Door closed")
    command("testdoor inspect","Door closed")
    command("potterfix dig-pit","Dug pit kiln")
    command("cookfix seed-cook","Seeded cook supply")
    command("cookfix seed-baker-empty","Seeded baker supply")
    command("cookfix fill-bucket-1l","Filled bucket")
    command("arboristfix plant","Planted pine 1")
    command("time calendarspeedmul 0.01","")
    command("time set 20","")
    guard()


def tired():
    # Exercise the editor on the isolated mod copy before any resident exists.
    root=guard()
    path=root/"Villagers/assets/villagersample/config/arrivals.json"
    assert path.resolve()==path and root.is_relative_to(h.OUT.resolve())
    assert path.read_bytes()==(MOD/path.relative_to(root)).read_bytes()
    assert not (h.OUT/"tired-compile.json").exists()
    assert not any(i["code"].startswith("villagersample:resident-") for i in h.api("entities")["server"])
    data=json.loads(path.read_text(encoding="utf8"))
    assert all(data[name]==90 for name in crew)
    data.update({name:32 for name in crew})
    original=h.api("compile")["applyOnSave"]
    try:
        h.api("compile/mode",dict(applyOnSave=False))
        assert not h.api("compile")["applyOnSave"]
        assert guard()==root
        path.write_text(json.dumps(data,indent=2)+"\n",encoding="utf8")
        report=tool("vs_compile",mod="Villagers")
        save("tired-compile",report)
        assert arrival_energy()==32
    finally:
        assert guard()==root
        h.api("compile/mode",dict(applyOnSave=original))
    assert h.api("compile")["applyOnSave"]==original


def arrival_energy():
    if not (h.OUT/"tired-compile.json").exists():
        return 90
    report=load("tired-compile")
    row,=report["mods"]
    assert report["ok"] and row["mod"]=="Villagers" and row["result"]=="applied"
    assert row["inWorld"] and row["code"]["result"]=="up to date"
    assert row["content"]["files"]==["villagersample/config/arrivals.json"]
    assert all(row["content"][key]=="applied" for key in ("result","server","client"))
    assert row["pending"]==dict(code=[],content=[],rebuild=False)
    return 32


def check_enrollment(state,arrival):
    for name in crew:
        hired=load("hire-"+name)
        assert int(hired["watched"]["village:energy"])==arrival,(name,"arrival")
        for side in ("server","client"):
            actor=state[side][name]
            assert actor["id"]==hired["id"] and int(actor["watched"]["village:energy"])==arrival-8,(name,side)


def hire():
    for n,(who,(duty,spawn,bed,stand,_)) in enumerate(crew.items(),1):
        guard()
        if (h.OUT/("offer-"+who+".json")).exists():
            assert load("hire-"+who)["id"]==read(who)[0]["id"]
            command("villagepact roster","population ")
            continue
        if (h.OUT/("hire-"+who+".json")).exists():
            actor=load("hire-"+who)
        else:
            assert not h.api("entities?code=villagersample:resident-"+who)["server"]
            actor=tool("vs_spawn_entity",code="villagersample:resident-"+who,
                       x=spawn[0],y=spawn[1],z=spawn[2])
            time.sleep(1)
            save("hire-"+who,read(who)[0])
        assert actor["id"]==read(who)[0]["id"]
        assert int(load("hire-"+who)["watched"]["village:energy"])==arrival_energy(),who
        aim((bed[0],bed[1]-.25,bed[2]),stand)
        if n==1:
            command("villagepact found Oak","Founded Oak.")
        command("villagepact bed","Selected bed")
        if duty=="arborist":
            aim(at(63,17,5),at(65.5,17.5))
        offer=h.api("command",dict(text=f"/villagepact offer {actor['id']} {duty} day",wait_ms=750))
        save("offer-"+who,offer)
        print(who,offer["replies"])
        ticket=next(re.search(r"Considering ([a-f0-9]{32})",r["text"])[1] for r in offer["replies"] if r["type"]=="CommandSuccess")
        time.sleep(3)
        command("villagepact review "+ticket,"Full 24-hour agreement")
        command("villagepact confirm "+ticket,"Joined Oak.")
        time.sleep(3)
        command("villagepact roster","population "+str(n))
    save("crew",clock())
    assert len(clock()["People"])==len(crew)
    check_enrollment(snapshot(),arrival_energy())


def stores():
    return {name:nav.block(r[-1]) for name,r in crew.items()}


def order():
    guard()
    command("villagepact roster","population 6")
    assert all(not p["Order"] and not p["Last"] for p in clock()["People"].values())
    before=stores()
    for chest in before.values():
        assert all(not slot["code"] for slot in chest["server"]["inventory"]["slots"])
    save("before",before)
    for name in ("tala","enno","bera","ivo","pia","otto"):
        key=crew[name][0]
        actor=read(name)[0]
        who=str(actor["id"])
        assert actor["id"]==load("hire-"+name)["id"]
        if actor["watched"].get("village:"+key+"Order"):
            assert actor["watched"]["village:activity"]=="Waiting for shift"
            continue
        # Two openings allow the independent fires to be lit before closing.
        command("villagepact startat "+("20:20" if name in ("tala","enno") else "20:40"),
                "New specialist orders")
        if name=="tala":
            aim(pottery.SUPPLY_CHEST,pottery.SUPPLY_STAND)
            command("villagepact supply","Selected supply at 59, 4, 30")
            aim(crew[name][-1],at(62.5,27.5))
            command("villagepact store","Selected store at 61, 4, 28")
            aim(pottery.KILN_FLOOR,pottery.KILN_STAND)
            if "woodenfence" in nav.block(pos(60,24))["server"]["block"]:
                command("villagepact kiln","Clear fuel within two blocks",True)
                assert not read(name)[0]["watched"].get("village:potterOrder")
                command("testdoor surround","Stone surround with fire spread enabled")
                save("surround",nav.block(pos(60,24)))
            command("villagepact kiln","Selected kiln at ")
            aim(pottery.BENCH_FLOOR,pottery.BENCH_STAND)
            if nav.block(at(60,26,7))["server"]["block"]=="game:air":
                stock=nav.block(pottery.SUPPLY_CHEST)["server"]["inventory"]
                command("villagepact potter "+who,"Shelter the kiln from rain",True)
                assert not read(name)[0]["watched"].get("village:potterOrder")
                assert stock==nav.block(pottery.SUPPLY_CHEST)["server"]["inventory"]
                command("testdoor shelter","Stone roof finished")
            command("testdoor sheltercheck","Sheltered flame below height")
            save("shelter",nav.block(at(60,26,7)))
            command("villagepact potter "+who,"Pottery ordered.")
        if name=="enno":
            glass.dispatch_glass(who)
        if name=="bera":
            aim(at(50.5,28.5,4.8),at(52.45,30.4))
            command(smith.hammer_command(actor),"Copper hammer ordered.")
        if name=="ivo":
            aim(forest.TOOLS_CHEST,forest.TOOLS_STAND)
            command("villagepact supply","Selected supply at 61, 4, 16")
            aim(crew[name][-1],at(62.5,18.5))
            command("villagepact store","Selected store at 63, 4, 17")
            aim(*forest.TREES[1])
            command("villagepact timber "+who,"Timber harvest ordered.")
        if name=="pia":
            # Sight both chest faces from the clear aisle between them.
            aim(kitchen.COOK_SUPPLY,kitchen.COOK_STORE_STAND)
            command("villagepact supply","Selected supply at 47, 4, 5")
            aim(kitchen.COOK_STORE,kitchen.COOK_STORE_STAND)
            command("villagepact store","Selected store at 49, 4, 5")
            aim(kitchen.COOK_PIT,kitchen.COOK_PIT_STAND)
            command("villagepact cook "+who,"Cooking ordered.")
        if name=="otto":
            kitchen.dispatch_baker(who)
        assert read(name)[0]["watched"]["village:activity"]=="Waiting for shift"
    save("queued",h.api("entities"))
    guard()


def snapshot():
    both=h.api("entities")
    result={}
    for side in ("server","client"):
        people={i["code"].split("resident-")[-1]:i for i in both[side] if i["code"].startswith("villagersample:resident-")}
        assert set(people)==set(crew)
        for name,person in people.items():
            assert person["alive"] and person["id"]==load("hire-"+name)["id"]
            assert person["watched"]["village:identity"]==load("hire-"+name)["watched"]["village:identity"]
        result[side]=people
    result["clock"]=clock()
    assert result["clock"]["World"]==load("crew")["World"]
    return result


def witness():
    guard()
    sample=snapshot()
    sample["bed"]={name:nav.block(r[2]) for name,r in crew.items()}
    sample["store"]=stores()
    sample["mode"]=h.api("viewport")
    sample["status"]=h.api("status")
    return sample


def view(name,row):
    i=row["server"][name]
    state=i["watched"]["village:activity"]
    x,y,z=[i[k] for k in "xyz"]
    if state=="Sleeping":
        location=crew[name][3] if name!="bera" else at(50.7,32.6)
    elif name=="bera":
        location=at(52.45,30.4) if z>512027.5 else at(46,25.3)
    elif name=="tala":
        location=at(65.4,26.5) if z<512029 else at(61.5,31.5)
    elif name=="enno":
        location=at(75.45,29.4) if z>512027 else at(71.5,21)
    elif name=="ivo":
        location=at(64.7,13.6) if z<512016 else at(65,19)
    elif name=="pia":
        location=at(49.6,7.7)
    else:
        location=at(52.5,8.6)
    h.api("teleport",dict(zip("xyz",location)))
    time.sleep(.18)
    h.api("look",dict(x=x,y=y+(.42 if state=="Sleeping" else .83),z=z))
    time.sleep(.11)


def speed(multiplier):
    guard()
    command(f"time calendarspeedmul {multiplier}","")


def current_time():
    replies=h.api("command",dict(text="/time",wait_ms=350))["replies"]
    return next(r["text"] for r in replies if r["text"].startswith("Server time:"))


def equipment():
    points={f"{x},{z}":pos(x,z) for x,z,_,_ in load("site")}
    points.update(kiln=pottery.KILN_POS,tree=forest.TREES[1][0],door=pos(50,27))
    return {name:nav.block(p) for name,p in points.items()}


def conditions():
    guard()
    return {f"{x},{z}":tool("vs_get_block",x=512000+x,y=4,z=512000+z,condition_world=world.context()[0])
            for x,z,code,_ in load("site") if "chest" in code}


def capture(row,name,number):
    view(name,row)
    row["camera"]=name
    row["image"]=f"film/{number:04}"
    photo(row["image"])


def record():
    # From the first opening to the final receipt, the only writes available to
    # this observer are calendar pacing and camera placement. No retries.
    (h.OUT/"film").mkdir()
    state=witness()
    arrival=arrival_energy()
    check_enrollment(state,arrival)
    assert all(i["watched"]["village:activity"]=="Waiting for shift" for i in state["server"].values())
    save("opening",state)
    save("initial-stock",conditions())
    save("initial-equipment",equipment())
    print(current_time())
    speed(2)
    phase="start"
    begin=time.monotonic()
    seen={}
    number=0
    slow=False
    with (h.OUT/"shift.jsonl").open("x",encoding="utf8") as trace:
        while time.monotonic()-begin<850:
            guard()
            row=snapshot()
            row["at"]=round(time.monotonic()-begin,2)
            row["phase"]=phase
            watches={name:i["watched"] for name,i in row["server"].items()}
            active=[]
            sleeping=[]
            ready=[]
            for name,w in watches.items():
                act=w.get("village:activity","")
                job=w.get("village:job")
                dec=w.get("village:decision","")
                key=(dec,w.get("village:result"),act.split(" \u00b7")[0])
                if key!=seen.get(name):
                    print(row["at"],name,job,*key,w.get("village:"+crew[name][0]+"Problem",""))
                    seen[name]=key
                if act=="Sleeping":
                    occ=nav.block(crew[name][2])["server"]["blockEntityData"]["mountedByEntityId"]
                    row.setdefault("bed",{})[name]=int(occ)
                    if int(occ)==row["server"][name]["id"]:
                        sleeping.append(name)
                elif job!="done" and act!="Waiting for shift":
                    active.append(name)
                if dec in ("equip","gather") or int(w["village:energy"])<arrival-8:
                    ready.append(name)
            if phase=="start" and active:
                speed(.05)
                phase="lighting"
            elif phase=="lighting" and all(watches[k].get("village:decision")=="fire" for k in ("tala","enno")):
                save("lit",equipment())
                speed(3)
                phase="opening"
            elif phase=="opening" and "bera" in active:
                speed(.05)
                phase="work"
            elif phase=="work" and len(ready)==6:
                # Cross 21:00 only after each first operation has started.
                speed(30)
                time.sleep(.27)
                speed(.5)
                print(current_time())
                phase="closing"
            elif phase=="closing" and len(sleeping)==6:
                save("asleep",witness())
                save("night-stock",conditions())
                save("night-equipment",equipment())
                for name in crew:
                    shot=snapshot()
                    shot.update(at=round(time.monotonic()-begin,2),phase="asleep")
                    capture(shot,name,number)
                    trace.write(json.dumps(shot)+"\n")
                    number+=1
                save("still-asleep",witness())
                speed(18)
                phase="night"
            elif phase=="night" and any(w.get("village:bedLeft") for w in watches.values()):
                speed(3.2)
                phase="resuming"
            elif phase=="resuming" and all(w.get("village:bedLeft") for w in watches.values()):
                save("morning",witness())
                print(current_time())
                phase="morning"
            elif phase=="morning" and not slow and (watches["bera"].get("village:decision")=="heat" or
                    watches["tala"].get("village:result")=="fire completed"):
                speed(.8)
                slow=True
            if phase=="morning" and slow and watches["tala"].get("village:decision")=="fire" and (
                    watches["bera"].get("village:job")=="done"):
                speed(5)
                slow=False
            if any(w.get("village:job")=="blocked" or "review" in w.get("village:activity","").lower() for w in watches.values()):
                trace.write(json.dumps(row)+"\n")
                save("blocked",witness())
                speed(.01)
                raise RuntimeError("Review physical state before proceeding")
            if active and phase not in ("opening","start"):
                name=active[(number//2)%len(active)]
                if phase=="closing" and watches[name]["village:activity"]=="Walking to bed":
                    name="bera" if "bera" in active else name
                capture(row,name,number)
                number+=1
            else:
                time.sleep(.18)
            trace.write(json.dumps(row)+"\n")
            trace.flush()
            if all(w.get("village:result")=="deposit completed" for w in watches.values()):
                speed(.01)
                print(current_time())
                time.sleep(2)
                save("delivered",witness())
                save("final-equipment",equipment())
                save("final-stock",conditions())
                return
    speed(.01)
    raise AssertionError("Shift timed out")


def backup(label):
    _,root,path=world.context()
    dest=home/label
    dest.mkdir()
    shutil.copy2(path,dest/path.name)
    for folder in (root/"Villagers",home/"residents",home/"engine"):
        shutil.copytree(folder,dest/folder.name)


def reopen():
    before=load("delivered")
    guard()
    assert all(p["Completed"]==1 and not p["Pending"] and not p["Order"] for p in before["clock"]["People"].values())
    save("pre-reload",witness())
    logs=h.logs_dir()
    shutil.copytree(logs,h.OUT/"first-logs")
    world.stop()
    backup("finished")
    pid=world.play()
    assert pid!=load("initial")["process"]
    save("oak-reopen",dict(process=pid))
    time.sleep(3)
    restored()


def restored():
    smith.continuing="resumed"
    guard()
    speed(.01)
    command("villagepact roster","population 6")
    save("reopened",witness())
    save("reopened-stock",conditions())
    save("reopened-equipment",equipment())
    for name,verb in zip(crew,("hammer","timber","potter","glass","cook","baker")):
        resident=read(name)[0]
        x,y,z=(resident[k] for k in "xyz")
        aim((x,y+.7,z),crew[name][3] if name not in ("ivo","enno") else
            (at(65,19) if name=="ivo" else at(72.5,21.5)))
        command(f"villagepact {verb} {resident['id']}","Order already recorded",True)
    time.sleep(2)
    save("replay",witness())
    save("replay-stock",conditions())


# Audit stored game observations separately from the driver. Missing views fail.
recipes={
    "bera": ("hammer-copper","gather smelt cast equip heat shape haft","hammer-copper:1"),
    "ivo": ("logs","equip fell collect stow_tool","log-placed-pine-ud:4"),
    "tala": ("blue-clay-bowl","gather form build_kiln fire retrieve stow_tool","bowl-blue-fired:1"),
    "enno": ("plain-glass","gather load fire break_bloomery collect stow_tool","glass-plain:2"),
    "pia": ("spelt-porridge","gather load cook stow_tool","bowl-blue-meal:1 claypot-blue-cooked:1"),
    "otto": ("spelt-bread","gather mix_dough preheat wait_heat load_dough bake stow_tool","bread-spelt-perfect:1"),
}

# The custody state at the first closing. Unattended fires already contain inputs.
cargo={
    "bera": "firewood:1 charcoal:10 nugget-nativecopper:20 firestarter:1 tongs:1 crucible-blue-fired:1",
    "ivo": "axe-felling-copper:1",
    "tala": "firestarter:1",
    "enno": "firestarter:1 pickaxe-copper:1",
    "pia": "claypot-blue-fired:1 bowl-blue-fired:1 grain-spelt:4 firewood:3 firestarter:1",
    "otto": "flour-spelt:1 woodbucket:1 firewood:4 firestarter:1",
}


def contents(inventory):
    return " ".join(f"{i['code'].removeprefix('game:')}:{i['count']}" for i in inventory["slots"] if i["count"])


def profile(record,duty):
    selected,=[p for p in record["clock"]["People"].values() if p["Training"]==duty]
    return selected


def check_recovery(trace,name,resting,bed_left):
    # The six physical wakeups and Society Sim confirmations can span ticks.
    states=[r["server"][name]["watched"] for r in trace]
    energy=[int(w["village:energy"]) for w in states]
    gains=[(a,b,w) for a,b,w in zip(energy,energy[1:],states[1:]) if b>a]
    assert len(gains)==1,(name,"expected one recovery")
    before,after,w=gains[0]
    assert before==resting and after==min(100,resting+60),(name,before,after)
    assert w.get("village:bedLeft")==bed_left and w.get("village:result")=="rest completed",name
    return after


def check_shift():
    opening=load("opening")
    arrival=arrival_energy()
    check_enrollment(opening,arrival)
    asleep=load("asleep")
    late=load("still-asleep")
    morning=load("morning")
    delivered=load("delivered")
    phases=[opening,asleep,late,morning,delivered]
    assert len(set(r[2] for r in crew.values()))==6
    assert len(set(r[-1] for r in crew.values()))==6
    assert len(set(i["id"] for i in opening["server"].values()))==6
    assert len(set(i["watched"]["village:identity"] for i in opening["server"].values()))==6
    assert all(r["status"]["process"]==load("initial")["process"] and
               r["status"]["world"]==load("fixture")["world"] for r in phases)
    trace=[json.loads(line) for line in (h.OUT/"shift.jsonl").read_text(encoding="utf8").splitlines()]
    assert all(r["clock"]["World"]==opening["clock"]["World"] and len(r["clock"]["People"])==6
               for r in trace+phases)
    tickets=set()
    report={}
    for name,(duty,_,bed,_,store) in crew.items():
        product,chain,goods=recipes[name]
        steps=chain.split()
        initial=opening["server"][name]
        w=initial["watched"]
        key="village:"+duty+"Order"
        ticket=w[key]
        tickets.add(ticket)
        grant=profile(opening,duty)["Grant"]
        assert grant and not profile(opening,duty)["Order"]
        assert grant in str(load("offer-"+name)["replies"])
        for r in trace+phases:
            for side in ("server","client"):
                person=r[side][name]
                assert person["id"]==initial["id"] and person["alive"]
                assert person["watched"]["village:identity"]==w["village:identity"]
                assert person["watched"][key]==ticket
            current=profile(r,duty)
            assert current["Grant"]==grant and current["Order"] in (None,ticket)
        assert not contents(initial["villagerInventory"])
        assert not contents(opening["store"][name]["server"]["inventory"])
        night=[r for r in trace if r["server"][name]["watched"].get("village:dayAction")=="rest"]
        assert len(night)>=2
        for r in (asleep,late):
            assert int(r["bed"][name]["server"]["blockEntityData"]["mountedByEntityId"])==initial["id"]
            awake=r["server"][name]["watched"]
            resident=profile(r,duty)
            assert resident["Order"]==ticket and resident["Pending"]==awake["village:bedReceipt"]
            assert awake["village:decision"]=="rest" and awake["village:activity"]=="Sleeping"
            assert not contents(r["store"][name]["server"]["inventory"])
        boundary=steps.index(profile(asleep,duty)["Condition"])
        assert 0<boundary<len(steps)
        resting=arrival-8-2*boundary
        for r in [asleep,late]+night:
            assert contents(r["server"][name]["villagerInventory"])==cargo[name], (name,r["server"][name])
            assert int(r["server"][name]["watched"]["village:energy"])==resting
        for r in [asleep,late,delivered]:
            assert r["server"][name]["villagerInventory"]==r["client"][name]["villagerInventory"]
        for r in [morning,delivered]:
            assert int(r["bed"][name]["server"]["blockEntityData"]["mountedByEntityId"])==0
        end=delivered["server"][name]["watched"]
        recovered=check_recovery(trace,name,resting,end["village:bedLeft"])
        assert int(end["village:energy"])==recovered-2*(len(steps)-boundary)
        entered=float(end["village:bedEntered"])
        left=float(end["village:bedLeft"])
        assert entered%24>=21 and left//24==entered//24+1 and 6<=left%24<7
        fact=json.loads(end["village:fact-1"])
        assert fact["Ticket"]==ticket and fact["Duty"]==duty and fact["Product"]==product
        assert fact["Site"]==f"{duty}/0/{store[0]}/{store[1]}/{store[2]}"
        assert left<fact["Hour"] and fact["Hour"]//24==left//24
        assert end["village:work-1"] and end["village:job"]=="done" and end["village:result"]=="deposit completed"
        assert end["village:orders"]==end["village:rests"]=="1" and not end.get("village:unsettled")
        p=profile(delivered,duty)
        assert p["Last"]==ticket and p["Completed"]==1 and not p["Order"] and not p["Pending"]
        assert all(end[k]==delivered["client"][name]["watched"][k] for k in
                   ("village:fact-1","village:orders","village:rests","village:result","village:energy"))
        box=delivered["store"][name]
        assert box["server"]["block"].startswith("game:chest-") and box["server"]["inventory"], (name,"lost store",store)
        assert box["inventory"]==box["server"]["inventory"]
        stored=contents(box["inventory"])
        if name=="ivo":
            assert goods in stored.split() and all(item.split(":")[0] in
                ("log-placed-pine-ud","stick","treeseed-pine") for item in stored.split())
        else:
            assert stored==goods,(name,stored,goods)
        report[name]=dict(id=initial["id"],ticket=ticket,before=steps[:boundary],overnight=cargo[name],
                          energy=dict(arrival=arrival,enrolled=arrival-8,asleep=resting,awake=recovered,
                                      delivered=int(end["village:energy"])),
                          entered=entered,left=left,after=steps[boundary:],delivered=fact["Hour"],goods=stored)
        print("PASS",name,stored,entered,left,fact["Hour"])
    for sample in phases:
        mode=sample["mode"]
        assert mode["mode"]=="free" and not mode["mouseGrabbed"] and mode["pointerMoves"]==mode["captures"]==0
    assert len(tickets)==6
    assert delivered["server"]["bera"]["watched"]["village:blows"]=="38"
    save("verified-shift",report)


def stock_check(label):
    stock=load(label+"-stock")
    def slots(key):
        block=stock[key]
        server=block["server"]["inventory"]["slots"]
        assert [{k:v for k,v in i.items() if k!="condition"} for i in server]==block["inventory"]["slots"],key
        return server
    for key in stock:
        slots(key)
    def items(key):
        return contents(dict(slots=slots(key)))
    bricks=int(load("delivered")["server"]["enno"]["watched"]["village:glassBricks"])
    assert bricks>0 and not load("initial-stock")["70,28"]["server"]["inventory"]["slots"][4]["count"]
    for key,expected in {
        "48,24":"","50,32":"hammer-copper:1",
        "61,16":"axe-felling-copper:1 treeseed-pine:2",
        "59,30":"clay-blue:15 drygrass:6 stick:8 firewood:8 firestarter:1",
        "70,28":f"ore-quartz:12 charcoal:15 firestarter:1 pickaxe-copper:1 burnedbrick-fire:{bricks}",
        "47,5":"claypot-blue-fired:1 bowl-blue-fired:1 grain-spelt:4 firewood:3 firestarter:1",
        "56,6":"flour-spelt:2 woodbucket:1 firewood:6 firestarter:1"
    }.items():
        assert items(key)==expected,(key,items(key))
    for key,index,wear in [("51,28",0,500),("50,32",0,462),("61,16",0,246),("59,30",4,19),
                           ("70,28",2,19),("70,28",3,299),("47,5",4,19),("56,6",3,19)]:
        assert slots(key)[index]["condition"]["remaining"]==wear,key
    assert slots("56,6")[1]["condition"]["litres"]==0
    assert load("initial-stock")["56,6"]["server"]["inventory"]["slots"][1]["condition"]["litres"]==1
    for i in slots("49,5")[:2]:
        assert i["condition"]==dict(recipeCode="porridge",quantityServings=1,
                                     contents=[dict(code="game:grain-spelt",count=1)]*2)
    print("PASS",label,"supply use, wear, meal contents, bucket volume and chest parity")
    return {key:slots(key) for key in stock}


def verify_reload():
    check_shift()
    receipts()
    expected=load("delivered")
    before=stock_check("final")
    for label in ("reopened","replay"):
        now=load(label)
        assert before==stock_check(label)
        assert expected["status"]["world"]==now["status"]["world"]
        assert expected["status"]["process"]!=now["status"]["process"]
        assert expected["clock"]==now["clock"]
        for name,(duty,*_) in crew.items():
            prior=expected["server"][name]
            for side in ("server","client"):
                restored=now[side][name]
                assert restored["id"]==prior["id"] and restored["alive"]
                assert restored["villagerInventory"]==prior["villagerInventory"],(name,side)
                for k in ("identity",duty+"Order","fact-1","work-1","bedEntered","bedLeft","orders","rests","energy","job","result"):
                    assert restored["watched"]["village:"+k]==prior["watched"]["village:"+k],(name,side,k)
            assert int(now["bed"][name]["server"]["blockEntityData"]["mountedByEntityId"])==0
        print("PASS",label,"no duplicated goods, changes of actor, pack, order, or simulation generation")


def receipts():
    # The observations connect server tokens to the matching saved agent and
    # order. A log alone would not identify the person who made each item.
    log=(h.OUT/"first-logs"/"server-main.log").read_text(encoding="utf8",errors="replace")
    issued=re.findall(r"Village Society Sim intent (\w+) (\w+) score",log)
    responses=re.findall(r"Village Society Sim receipt (\w+) (\w+) (\w+)",log)
    assert len(issued)==len(responses)==len(set(t for t,_ in issued))==len(set(t for t,_,_ in responses))
    assert dict(issued)=={t:v for t,v,_ in responses}
    assert all(state=="completed" or (state=="declined" and verb=="fire") for _,verb,state in responses)
    assert len(re.findall(r"Village passage \w+ entry ",log))==len(re.findall(r"Village passage \w+ exit ",log))>=2
    assert len([1 for _,v,s in responses if v=="deposit" and s=="completed"])==6
    assert len([1 for _,v,s in responses if v=="rest" and s=="completed"])==6
    assert not re.search(r"\[(Fatal|Error)\]",log)
    client=(h.OUT/"first-logs"/"client-main.log").read_text(encoding="utf8",errors="replace")
    assert not re.search(r"\[(Fatal|Error)\]|old=game:fire\s*$",client,re.M)
    assert "granite" in load("surround")["server"]["block"]
    assert "granite" in load("shelter")["server"]["block"]
    for name in ("lit","night-equipment"):
        fired=load(name)
        assert fired["kiln"]["server"]["blockEntityData"]["lit"]=="True"
        assert fired["72,30"]["server"]["blockEntityData"]["burning"]=="1"
    print("PASS",len(responses),"unique physical responses")
    stage={name:[] for name in crew}
    report=load("verified-shift")
    for line in (h.OUT/"shift.jsonl").read_text(encoding="utf8").splitlines():
        r=json.loads(line)
        for name in crew:
            m=profile(r,crew[name][0])
            if m["Order"]:
                assert m["Order"]==report[name]["ticket"]
                if not stage[name] or stage[name][-1]!=m["Condition"]:
                    stage[name].append(m["Condition"])
    for name in crew:
        assert stage[name]==recipes[name][1].split()+["deposit"],(name,stage[name])
    save("stages",stage)


def main():
    sys.stdout.reconfigure(errors="backslashreplace")
    assert __debug__ and re.fullmatch("smith23-six[0-9]+",sys.argv[1]) and home.name==sys.argv[1]
    world.select("run/paired/"+sys.argv[1])
    ops={"start":condition.start,"village":village,"bind":smith.bind,"tired":tired,"hire":hire,"order":order,"record":record,
         "reopen":reopen,"restored":restored,"check":check_shift,"verify":verify_reload}
    for op in sys.argv[2:]:
        ops[op]()


if __name__=="__main__":
    main()

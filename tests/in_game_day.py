"""From vs-live with its game lock, mod build lock and isolated simulation home."""
import re
from in_game_mill import MOD, world, nav, h, home, condition, tool, load, save, command, shutil, time, sys

def guard():
    name, root, slot = world.context()
    assert slot.is_file() and h.api("status")["world"]==name
    assert not h.api("failures")["failures"]
    mouse=h.api("viewport")
    assert not mouse["mouseGrabbed"] and not mouse["captures"] and not mouse["pointerMoves"]
    for src in (MOD/"Villagers").rglob("*"):
        if src.is_file():
            assert (root/"Villagers"/src.relative_to(MOD/"Villagers")).read_bytes()==src.read_bytes()
    return name

def check_join(joined,initial):
    if joined.get("opened") is not True or joined.get("joined") is not True:
        failures=h.api("failures")
        save("join-failures",failures)
        reason=joined.get("reason") or "Editor did not confirm the live join"
        # condition.start creates a fresh process. The full history belongs
        # to this attempt and must remain visible to the clean-session guard.
        errors=[f.get("error") or f.get("what") for f in failures["failures"]]
        raise AssertionError("\n".join([reason,*filter(None,errors)]))
    assert joined.get("engineRelaunched") is False, "Live import must keep the engine"
    assert joined.get("world")==initial["world"]==guard(), "Live import changed the world"
    assert h.api("status")["process"]==initial["process"], "Live import changed the process"


def start():
    condition.start()
    name, root, _=world.context()
    mod=root/"Villagers"
    shutil.copytree(MOD/"Villagers",mod)
    joined=h.editor("open",{"mod":str(mod)})
    save("join",joined)
    initial=load("initial")
    assert initial["world"]==name
    check_join(joined,initial)

def set_block(at,code):
    assert nav.block(at)["block"]=="game:air"
    assert nav.block((at[0],at[1]-1,at[2]))["block"].startswith("game:soil-")
    h.api("block",dict(zip("xyz",at),code=code))
    def both():
        b=nav.block(at)
        return b["block"]==b["server"]["block"]==code
    h.wait(both,6)

def aim(at,dy):
    x,y,z=at
    h.api("teleport",dict(x=x+.5,y=y,z=z+2.5))
    time.sleep(.75)
    h.api("look",dict(x=x,y=y+dy,z=z))
    time.sleep(.7)

def fixture():
    guard()
    assert not (h.OUT/"layout.json").exists()
    pos=h.api("player")["pos"]
    x,y,z=(int(pos[k]) for k in "xyz")
    assert not any(row["code"] for row in h.api("hotbar"))
    rows=[]
    for dx in (-3,3):
        q=(x+dx,y,z)
        bed=(x+dx,y,z+7)
        face="west" if dx<0 else "south"
        foot=(bed[0]-1,y,bed[2]) if dx<0 else (bed[0],y,bed[2]+1)
        for at,code in [(q,"quern-granite"),(bed,"bed-wood-head-"+face),(foot,"bed-wood-feet-"+face)]:
            set_block(at,"game:"+code)
        eid=tool("vs_spawn_entity",code="villagersample:resident-orin",x=q[0]+.5,y=y+.1,z=z+1.5)["id"]
        rows.append(dict(id=eid,bed=bed,q=q))
    save("layout",dict(rows=rows,player=pos))
    command("villagepact found Oak","Founded Oak.")
    h.api("look",dict(zip("xyz",rows[0]["q"])))
    time.sleep(.7)
    command("villagepact daystock","contracted miller",True)
    guard()

def stock():
    guard()
    rows=load("layout")["rows"]
    command("giveitem game:grain-spelt 4","gave 4x")
    for row in rows:
        xq,yq,zq=row["q"]
        h.api("teleport",dict(x=xq+2.5,y=yq,z=zq+.5))
        time.sleep(.7)
        h.api("look",dict(x=xq,y=yq+.45,z=zq))
        time.sleep(.7)
        command("villagepact daystock","Loaded two spelt grain.")
        command("villagepact daystock","idle empty quern",True)
    h.api("teleport",load("layout")["player"])
    time.sleep(.8)
    guard()

def hire(short_first=False):
    guard()
    data=load("layout")
    for row in data["rows"]:
        if row==data["rows"][0]:
            aim(row["bed"],-.25)
        else:
            x,y,z=row["bed"]
            h.api("teleport",dict(x=x+2.5,y=y,z=z+.5))
            time.sleep(.8)
            h.api("look",dict(x=x,y=y-.25,z=z))
            time.sleep(.7)
        command("villagepact bed","Selected bed")
        term="" if short_first and row==data["rows"][0] else " day"
        result=h.api("command",dict(text=f"/villagepact offer {row['id']} mill{term}",wait_ms=750))
        print(result)
        ticket=re.fullmatch(r"Considering ([a-f0-9]{32})\. Review before confirming\.",result["replies"][0]["text"])[1]
        save("offer-"+str(row["id"]),result)
        time.sleep(.6)
        command("villagepact review "+ticket,"Full 24-hour agreement" if term else "Milling in exchange")
        command("villagepact confirm "+ticket,"Joined Oak.")
    h.api("teleport",data["player"])
    time.sleep(.8)
    command("villagepact roster","population 2")

def observe():
    rows=load("layout")["rows"]
    people=h.api("entities?code=villagersample:resident-orin")
    current=[]
    for person in rows:
        s,c=[next(r for r in people[side] if r["id"]==person["id"] and r["alive"]) for side in ("server","client")]
        a=s["watched"]
        assert a["village:identity"]==c["watched"]["village:identity"]
        bed=nav.block(person["bed"])
        q=nav.block(person["q"])
        occ=bed["server"]["blockEntityData"]["mountedByEntityId"]
        assert int(occ) in (0,s["id"])
        current.append(dict(person=s["id"],pos=[round(s[k],2) for k in "xyz"],
            activity=a["village:activity"],energy=a["village:energy"],rests=a.get("village:rests","0"),
            orders=a.get("village:orders","0"),occupant=occ,
            stock=[(i["code"],i["count"]) for i in q["server"]["inventory"]["slots"]]))
    return current

def denials():
    name=guard()
    assert re.fullmatch("vs-live-test-[a-f0-9]{10}",name)
    data=load("layout")
    first,second=data["rows"]
    cmd=f"villagepact daystart {first['id']} {second['id']}"
    command(f"villagepact daystart {first['id']} {first['id']}","two different",True)
    x,y,z=first["bed"]
    head=(x,y,z)
    foot=(x-1,y,z)
    assert nav.block(head)["block"]=="game:bed-wood-head-west"
    assert int(nav.block(head)["server"]["blockEntityData"]["mountedByEntityId"])==0
    h.api("block",dict(x=x,y=y,z=z,code="game:air"))
    h.wait(lambda:nav.block(head)["server"]["block"]=="game:air",6)
    command(cmd,"Missing, occupied or blocked bed",True)
    for at,part in [(head,"head"),(foot,"feet")]:
        code="game:bed-wood-"+part+"-west"
        if nav.block(at)["block"]=="game:air":
            set_block(at,code)
        assert nav.block(at)["server"]["block"]==code
    # A third, uncontracted resident occupies the actual seat. The probe can only
    # seat its own adjacent guest on this disposable bed, then release that guest.
    assert nav.block((x+1,y,z))["block"]=="game:air"
    guest=tool("vs_spawn_entity",code="villagersample:resident-nell",x=x+1.5,y=y+.1,z=z+.5)["id"]
    assert type(guest) is int and guest>0
    source="""
using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
public sealed class GuestProbe : ModSystem
{
    public override void StartServerSide(ICoreServerAPI api)
    {
        api.ChatCommands.Create("dayguest").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
            .WithDescription("Seat the isolated fixture guest.")
            .WithArgs(api.ChatCommands.Parsers.Word("action"))
            .HandleWith(args=>{
                var w=api.World;
                var p=new BlockPos(@POS@,0);
                if (w.WorldName!="@NAME@" || w.WorldName!=Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
                    w.AllOnlinePlayers.Length!=1 || w.Claims.TestAccess(args.Caller.Player,p,EnumBlockAccessFlags.Use)!=EnumWorldAccessResponse.Granted ||
                    w.BlockAccessor.GetBlockEntity(p) is not BlockEntityBed bed ||
                    w.GetEntityById(@GUEST@) is not EntityAgent r || !r.Alive ||
                    r.Code.ToString()!="villagersample:resident-nell" || r.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)>4)
                    return TextCommandResult.Error("Wrong guest fixture.");
                if ((string)args[0]=="seat" && bed.MountedBy==null && r.MountedOn==null &&
                    r.TryMount(bed) && bed.MountedBy==r) return TextCommandResult.Success("Guest seated.");
                if ((string)args[0]=="free" && bed.MountedBy==r && r.TryUnmount() && bed.MountedBy==null)
                    return TextCommandResult.Success("Guest released.");
                return TextCommandResult.Error("Unexpected guest state.");
            });
    }
}
"""
    _,root,_=world.context()
    test=root/"GuestProbe"
    test.mkdir()
    (test/"modinfo.json").write_text('{"type":"code","modid":"guestprobe","name":"GuestProbe","version":"0.0.1"}')
    (test/"Guest.cs").write_text(source.replace("@POS@",f"{x},{y},{z}").replace("@NAME@",name)
                               .replace("@GUEST@",str(guest)))
    pid=h.api("status")["process"]
    joined=h.editor("open",{"mod":str(test)})
    save("guest-join",joined)
    assert joined["joined"] and not joined["engineRelaunched"] and h.api("status")["process"]==pid
    command("dayguest seat","Guest seated.")
    bed=nav.block(head)
    save("other-occupant",bed)
    assert int(bed["server"]["blockEntityData"]["mountedByEntityId"])==guest
    command(cmd,"Missing, occupied or blocked bed",True)
    assert int(nav.block(head)["server"]["blockEntityData"]["mountedByEntityId"])==guest
    command("dayguest free","Guest released.")
    command("villagepact daystatus","No day started.")
    assert all(row["stock"]==[("game:grain-spelt",2),(None,0)] for row in observe())
    guard()

def launch():
    guard()
    existing=set((home/"days").glob("*/latest.json"))
    ids=" ".join(str(r["id"]) for r in load("layout")["rows"])
    command("villagepact daystart "+ids,"Opening shared day.")
    h.wait(lambda:set((home/"days").glob("*/latest.json"))-existing,22)
    checkpoint,=set((home/"days").glob("*/latest.json"))-existing
    save("timeline",checkpoint.parent.name)
    time.sleep(.5)
    command("villagepact daystatus","Day tick")
    command("village assign "+ids.split()[0],"No current village agreement",True)
    command("time calendarspeedmul 5","")

def wait_cycle(label,sleep):
    guard()
    trace=[]
    limit=time.monotonic()+165
    while time.monotonic()<limit:
        current=observe()
        if not trace or current!=trace[-1]:
            trace.append(current)
            save(label,trace)
            print([(r["person"],r["activity"],r["orders"],r["occupant"],r["energy"]) for r in current],flush=True)
        assert not any("suspended" in r["activity"].lower() for r in current)
        done=all(int(r["occupant"])==r["person"] for r in current) if sleep else all(
                r["orders"]=="2" and r["rests"]=="1" and r["energy"]=="92" for r in current)
        if done:
            command("time calendarspeedmul 0.5","")
            guard()
            return
        time.sleep(.55)
    raise AssertionError("Timed out waiting for both workers")

def inspect(label,sleep):
    guard()
    snapshot=observe()
    save(label,snapshot)
    both=h.api("entities?code=villagersample:resident-orin")
    save(label+"-residents",both)
    for row,r in zip(load("layout")["rows"],snapshot,strict=True):
        assert int(r["occupant"])==(row["id"] if sleep else 0)
        assert r["orders"]==("1" if sleep else "2") and r["rests"]==("0" if sleep else "1")
        assert r["energy"]==("82" if sleep else "92")
        person=[next(w for w in both[side] if w["id"]==row["id"]) for side in ("server","client")]
        assert person[0]["watched"]==person[1]["watched"]
        q=nav.block(row["q"])
        b=nav.block(row["bed"])
        save(label+str(row["id"]),dict(mill=q,bed=b))
        assert q["inventory"]==q["server"]["inventory"]
        assert r["stock"]==([("game:grain-spelt",1),("game:flour-spelt",1)] if sleep else
                           [(None,0),("game:flour-spelt",2)])
        if not sleep:
            assert sum(abs(int(n)-target) for n,target in zip(r["pos"],row["q"]))==1
    print(label,snapshot)

def read_checkpoint(directory,label):
    """Reopen a copy through the public CLI. Compare goals and identities with the server."""
    import json
    import hashlib
    import tempfile
    import subprocess
    from in_game_mill import os,Path
    assert re.fullmatch("[A-F0-9]{24}",directory)
    root=home/"days"/directory
    assert root.resolve()==root
    mark=json.loads((root/"latest.json").read_bytes())
    digest=mark["Digest"]
    assert re.fullmatch("[A-F0-9]{64}",digest)
    people=load(label+"-residents")["server"]
    rows=load("layout")["rows"]
    ids=[next(r["watched"]["village:identity"] for r in people if r["id"]==entry["id"]) for entry in rows]
    names=["npc/"+hashlib.sha256((directory+"/"+who).encode()).hexdigest().upper()[:24] for who in ids]
    with tempfile.TemporaryDirectory() as scratch:
        copy=Path(scratch)/"test.sim"
        shutil.copyfile(root/(digest+".checkpoint"),copy)
        assert hashlib.sha256(copy.read_bytes()).hexdigest().upper()==digest
        lines="".join(json.dumps(dict(id=i,op="autonomyStatus",data=dict(actorId=actor)))+"\n"
                      for i,actor in enumerate(names,1))
        env=dict(os.environ,SOCIETYSIM_ALLOW_METERED_PLAYER2="0")
        for key in ("PLAYER2_API_KEY","OPENROUTER_API_KEY"):
            env.pop(key,None)
        call=subprocess.run([home/"engine/SocietySim.Cli.exe","connect",root/"day-v1.json",copy],
                            text=True,input=lines,capture_output=True,timeout=15,check=True,env=env)
        hello,*answers=map(json.loads,call.stdout.splitlines())
    assert hello["ready"] and hello["world"]==directory and len(answers)==2
    actors=[]
    for index,answer in enumerate(answers):
        assert answer["ok"] and answer["id"]==index+1
        resp=answer["result"]
        assert resp["population"]==2 and resp["tick"]==mark["Tick"] and resp["batch"]==mark["Batch"]
        actor=resp["actor"]
        assert actor["profile"]["actorId"]==names[index]
        actors.append(actor)
    return mark,actors

def audit(directory,label,sleep):
    mark,actors=read_checkpoint(directory,label)
    rows=load("layout")["rows"]
    evidence=[]
    for index,actor in enumerate(actors):
        directions={d["report"]["goalId"]:d for d in actor["directions"]}
        assert len(actor["directions"])==len(directions)==len(actor["goals"])==3
        sites={}
        for goal in actor["goals"]:
            rule=goal["rule"]
            lead=directions[rule["goalId"]]
            report=lead["report"]
            assert report["actorId"]==actor["profile"]["actorId"] and report["targetId"]==rule["targetId"]
            assert report["goalRevision"]==rule["revision"] and report["source"]==rule["authority"]
            assert report["basis"]=="reported" and report["until"]==rule["end"]
            assert 0<=lead["checkedAt"]<=mark["Tick"]
            verb=rule["actionId"].split("/")[0]
            assert sites.setdefault(verb,report["siteId"])==report["siteId"]
        assert sites["rest"]!=sites["mill"] and sites["rest" if sleep else "mill"]==actor["place"]
        windows=sorted((g["rule"]["start"],g["rule"]["actionId"].split("/")[0],g.get("fulfilled"))
                       for g in actor["goals"])
        expected=[(start+index*8,verb) for start,verb in [(4,"mill"),(24,"rest"),(60,"mill")]]
        assert [(s,v) for s,v,_ in windows]==expected
        assert all(f==(None if sleep and i>0 else s) for i,(s,v,f) in enumerate(windows))
        if sleep:
            assert actor["step"]["actionId"].startswith("rest/") and not actor["waiting"]
        evidence.append(dict(person=rows[index]["id"],windows=windows,sites=sites,
                             checked={k:d["checkedAt"] for k,d in directions.items()}))
    assert len({site for person in evidence for site in person["sites"].values()})==4
    save(label+"-engine",dict(mark=mark,people=evidence))
    print("Confirmed engine batch",mark["Batch"],evidence)

def reload(label,sleep):
    inspect("before-"+label, sleep)
    audit(load("timeline"),"before-"+label,sleep)
    pid=h.api("status")["process"]
    world.stop()
    assert world.play()!=pid
    time.sleep(2)
    inspect("after-"+label, sleep)
    audit(load("timeline"),"after-"+label,sleep)
    before=load("before-"+label+"-residents")
    after=load("after-"+label+"-residents")
    for side in ("server","client"):
        def identities(rows):
            return {r["id"]:r["watched"]["village:identity"] for r in rows[side]}
        assert identities(before)==identities(after)
    h.screen(label)
    command("villagepact daystatus","Day tick")

def morning():
    inspect("morning-start",True)
    assert any(int(r[0]["occupant"]) and not int(r[1]["occupant"]) for r in load("evening"))
    for row in load("layout")["rows"]:
        x,y,z=row["q"]
        set_block((x,y,z+3),"game:planks-oak-we")
        assert nav.block((x,y+1,z+3))["block"]=="game:air"
        h.api("block",dict(x=x,y=y+1,z=z+3,code="game:planks-oak-we"))
        for height in (y,y+1):
            wall=nav.block((x,height,z+3))
            assert wall["block"]==wall["server"]["block"]=="game:planks-oak-we"
    command("time calendarspeedmul 5","")
    wait_cycle("morning",False)
    time.sleep(1)
    inspect("returned",False)
    audit(load("timeline"),"returned",False)
    assert any(trace[0]["rests"]=="1" and trace[1]["rests"]=="0" for trace in load("morning"))
    for i,row in enumerate(load("layout")["rows"]):
        assert any(trace[i]["activity"]=="Walking to the mill" for trace in load("morning"))
        assert any(trace[i]["activity"]=="Walking to bed" for trace in load("evening"))
        assert all(nav.block((row["q"][0],height,row["q"][2]+3))["server"]["block"]=="game:planks-oak-we"
                   for height in (row["q"][1],row["q"][1]+1))

def expire():
    guard()
    command("time add 7 hours","")
    time.sleep(.8)
    command("villagepact roster","population 0")
    command("villagepact daystatus","Active agreements 0.")
    command("village assign "+str(load("layout")["rows"][0]["id"]),"No current village agreement",True)
    inspect("expired",False)

if __name__=="__main__":
    assert __debug__ and re.fullmatch("day56-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    for op in sys.argv[2:]:
        {"start":start,"fixture":fixture,"hire":hire,"stock":stock,"launch":launch,"inspect":lambda: print(observe()),
         "denials":denials,"evening":lambda:wait_cycle("evening",True),"overnight":lambda:reload("sleep-reload",True),
         "again":lambda:reload("sleep-again",True),"morning":morning,"products":lambda:reload("products",False),
         "expire":expire}[op]()

"""Check the paired delivery, planting and optional textile evidence from one world."""
import hashlib
import json
from pathlib import Path
import re
import sys


def verify(lines, woven=False, sawn=False):
    mill = ["walk","fetch","walk","load","grind","collect","walk","deposit"]
    actions = 2*mill + ["walk","plant"]
    if woven:
        actions += ["walk"] + ["spin"]*4 + ["weave"]
    if sawn:
        assert woven
        actions += ["walk","saw"]
    closed = set()
    crossing = []
    pending = None
    for line in lines:
        event = re.search(r"Village Society Sim (intent|receipt) (\w+) (\w+) (\w+)",line)
        if event:
            kind,token,verb,value = event.groups()
            assert len(closed)<len(actions) and actions[len(closed)]==verb, (len(closed),verb)
            if kind=="intent":
                assert pending is None and token not in closed, "Duplicate action"
                pending = token
            else:
                assert token==pending and value=="completed", (verb,value)
                if len(closed) in (0,6,8,14):
                    assert crossing==["entry","exit"], ("Missing physical passage",len(closed),crossing)
                else:
                    assert not crossing, "Unexpected door interaction"
                closed.add(token)
                pending = None
                crossing.clear()
        elif "Village passage " in line:
            gate = re.search(r"Village passage (\w+) (entry|exit) at 512048, 4, 512010, .* open (True|False), originally open False",line)
            assert gate and gate[1]==pending and (gate[2]=="entry")== (gate[3]=="True"), "Invalid door transition"
            crossing.append(gate[2])
    assert len(closed)==len(actions) and pending is None and not crossing
    return len(closed)


def check(folder, woven=False, sawn=False):
    run = Path(folder).resolve(strict=True)
    root = Path(__file__).resolve().parents[1]
    assert run.parent == root.parent/"vs-live/run/paired" and re.fullmatch("trades36-[a-z0-9]+",run.name)
    count = verify((run/"receipts.txt").read_text(encoding="utf-8-sig").splitlines(),woven,sawn)
    def read(name):
        return json.loads((run/(name+".json")).read_bytes())
    assert read("source36")=={p.relative_to(root/"Villagers").as_posix():hashlib.sha256(p.read_bytes()).hexdigest()
                              for p in (root/"Villagers").rglob("*") if p.is_file()}
    before,after = read("before36-roster"),read("reloaded-roster")
    assert len(before)==len(after)==30 and read("before-save-roster")==after
    for name,state in before.items():
        assert state["village:identity"]==after[name]["village:identity"]
        if name not in ("Orin","Nell") and not (woven and name=="Elsa") and not (sawn and name=="Nico"):
            assert state==after[name]
    if sawn:
        assert after["Nico"]["village:orders"]=="1" and after["Nico"]["village:result"]=="saw completed"
        assert read("carpenter-ticket")["person"]==after["Nico"]["village:identity"]
        for label,done in (("initial",False),("final",True),("restored",True)):
            view = read("boards-"+label)
            slots = view["server"]["inventory"]["slots"]
            assert [{k:v for k,v in s.items() if k!="condition"} for s in slots]==view["inventory"]["slots"]
            assert slots[0]["condition"]==dict(nominal=250,remaining=249 if done else 250,explicitWear=done)
            assert slots[2]["condition"]==dict(nominal=500,remaining=500,explicitWear=False)
            wood = (4,"game:plank-oak",12) if done else (3,"game:log-placed-oak-ud",1)
            assert [(s["index"],s["code"],s["count"]) for s in slots if s["count"]]==[
                (0,"game:saw-copper",1),(1,"game:chisel-copper",1),(2,"game:hammer-copper",1),wood]
        print("PASS one log to 12 oak boards, saw 250 to 249, hammer 500 after reload")
    if woven:
        assert after["Elsa"]["village:orders"]=="1" and after["Elsa"]["village:result"]=="weave completed"
        assert read("weaver-ticket")["person"]==after["Elsa"]["village:identity"]
        expected = [[[0,"game:flaxfibers",16]]]
        for i in range(1,5):
            expected.append(([[0,"game:flaxfibers",16-4*i]] if i<4 else [])+[[1,"game:flaxtwine",i]])
        expected.append([[2,"game:linen-normal-down",1]])
        assert read("weaver-start")["stock"]==expected[0]
        assert read("weaver-end")["counts"]==expected
        observed = []
        for _,_,_,(_,_,client,server) in read("weaver-observed"):
            if client==server and (not observed or observed[-1]!=server):
                observed.append(server)
        assert observed==expected
        assert read("persisted-linen")==expected[-1] and read("weaver-reload-roster")==after
        print("PASS 16 flax fibers, four twine, one plain linen after reload")
    assert after["Orin"]["village:orders"]=="2" and after["Nell"]["village:orders"]=="1"
    assert before["Orin"]["village:energy"]=="90" and after["Orin"]["village:energy"]=="74"
    assert before["Nell"]["village:energy"]==after["Nell"]["village:energy"]
    for label,total in (("unassisted36",1),("roundtrip",2)):
        state = read(label+"-outcome")
        assert int(state["worker"]["watched"]["village:energy"]) == 90-8*total
        assert state["stock"]==[[0,"game:grain-spelt",4-total]] and not state["quern"]
        assert state["output"]==[[0,"game:flour-spelt",total]]
    assert read("reloaded-stock")==[[0,"game:treeseed-oak",3],[1,"game:treeseed-birch",4]]
    assert read("reloaded-bed")["block"]=="game:sapling-oak-free"
    print("PASS",count,"completed actions, four door crossings, two deliveries, one oak planted, 30 identities restored")


if __name__=="__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    assert sys.argv[2:] in ([],["--linen"],["--linen","--boards"])
    check(sys.argv[1],"--linen" in sys.argv[2:],"--boards" in sys.argv[2:])

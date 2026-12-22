"""From vs-live in the offline mill environment, game lock held. Use a fresh trades36-* folder."""
from in_game_mill import (h, nav, world, condition, delivery, membership, trades, doors, load, save,
                          data, read, command, tool, MOD, shutil, sys, time, employ_miller)
from shift import photo
from trade_sites import SITES
import hashlib
import json
import os
import re
from pathlib import Path


def guard():
    name, root, target = world.context()
    status = h.api("status")
    assert status["phase"] == "in world" and status["world"] == name and target.is_file()
    assert status["process"] == load("initial")["process"]
    assert not h.api("viewport")["mouseGrabbed"]
    return root


def check_source():
    root = guard()/"Villagers"
    def files(path):
        return {f.relative_to(path).as_posix(): hashlib.sha256(f.read_bytes()).hexdigest()
                for f in path.rglob("*") if f.is_file()}
    assert files(root) == files(MOD/"Villagers")
    return files(root)


def start():
    validate_roster()
    nav.layout()
    condition.start()
    bind()


def validate_roster():
    def unique(pairs):
        assert len(pairs) == len(dict(pairs)), "Duplicate roster key"
        return dict(pairs)
    def asset(path):
        return json.loads((MOD/"Villagers/assets/villagersample"/path).read_text(), object_pairs_hook=unique)
    names = {name.lower() for name,*_ in SITES}
    variants = asset("entities/resident.json")["variantgroups"][0]["states"]
    assert len(variants) == len(names) == len(SITES) and set(variants) == names
    assert set(asset("config/arrivals.json")) == names
    assert set(asset("lang/en.json")) == {"item-creature-resident-"+n for n in names}


def bind():
    root = guard()
    src = MOD/"Villagers"
    assert all(f.resolve() == f and (f.is_dir() or f.suffix in (".cs",".json")) for f in src.rglob("*"))
    scratch = root/"Villagers"
    shutil.copytree(src, scratch)
    result = h.editor("open", {"mod":str(scratch)})
    save("join36", result)
    assert result["joined"] and not result["engineRelaunched"], result
    save("source36", check_source())
    assert nav.block((512042,2,512006))["block"].startswith("game:soil-")
    spawn = tool("vs_spawn_entity",code="villagersample:resident-orin", x=512042.5,y=3.1,z=512006.5)
    time.sleep(1.5)
    assert read("orin")[0]["id"] == spawn["id"]
    nav.join()
    command("testlayout","differences 0")
    save("finished262-done", data("orin"))
    doors.join()
    trades.provision("stock36")
    delivery.install()
    print("Equipped original stations", guard())


def roster(label):
    nav.context()
    entities = h.api("entities")
    save(label+"-entities",entities)
    expected = {name:role for name,role,*_ in SITES}
    def people(side):
        return [e for e in entities[side] if e["code"].startswith("villagersample:resident-")]
    views = []
    for side in ("server","client"):
        residents = people(side)
        assert len(residents) == len(expected) and all(e["alive"] for e in residents), (side,len(residents))
        rows = {e["watched"]["village:name"]: e["watched"] for e in residents}
        assert {name:r["village:trade"] for name,r in rows.items()} == expected
        assert len({r["village:identity"] for r in rows.values()}) == len(expected)
        views.append(rows)
    assert views[0] == views[1]
    save(label+"-roster",views[0])
    print("Both sides",len(expected),"unique identities and professions")
    return views[0]


def populate():
    assert check_source() == load("source36")
    name,root = nav.context()
    cells,portals = nav.layout()
    assert len({(x,z) for _,_,x,z,_ in SITES}) == len(SITES)
    for person,role,x,z,_ in SITES[1:]:
        a,b = 512000+x,512000+z
        assert (a,4,b) not in portals
        for y,code in [(3,cells[a,3,b]),(4,"game:air"),(5,"game:air")]:
            trades.check_identity(nav.block((a,y,b)),code)
    for person,role,x,z,_ in SITES[1:]:
        guard()
        code = "villagersample:resident-"+person.lower()
        assert not h.api("entities?code="+code)["server"]
        result = tool("vs_spawn_entity",code=code,x=512000+x+.5,y=4.1,z=512000+z+.5)
        print(person,role,result["id"],flush=True)
    time.sleep(2)
    roster("before36")
    trades.verify("populated36")
    assert not h.api("failures")["failures"]


def mill():
    guard()
    assert roster("starting36") == load("before36-roster")
    doors.install()
    h.api("teleport",dict(x=512052.5,y=4,z=512007.5))
    time.sleep(1)
    command("villagepact found Oak","Founded Oak.")
    employ_miller("employ36")
    first_order()


def first_order():
    guard()
    assert not (h.OUT/"unassisted36.json").exists()
    before = delivery.audit("unassisted36-initial")
    assert before["stock"] == [(0,"game:grain-spelt",4)] and not before["output"] and not before["quern"]
    assert before["worker"]["villagerInventory"] is None
    do_order(before,(512048.5,4,512014.5),"unassisted36")
    after = roster("done36")
    before = load("before36-roster")
    assert all(after[n]==v for n,v in before.items() if n!="Orin")
    assert guard() and not h.api("viewport")["captures"]
    photo("store36")
    print("PASS independent milling and delivery with the other residents present")


def equip():
    import trade_equipment
    guard()
    trade_equipment.equip()
    assert roster("equipped36")==load("done36-roster")


def audit():
    import trade_equipment as eq
    validate_roster()
    root = Path(os.environ["APPDATA"])/"Vintagestory/assets"
    pages = root/"survival/config/handbook"
    english = (root/"game/lang/en.json").read_text(encoding="utf-8-sig")
    catalog = {}
    for path in sorted(pages.glob("*.json")):
        key = re.search(r'\btext:\s*"([^"]+)"',path.read_text(encoding="utf-8-sig"))
        if not key:
            continue
        catalog[int(path.name[:2])] = dict(file=path.name,key=key[1],
            localized=('"'+key[1]+'"') in english,sha256=hashlib.sha256(path.read_bytes()).hexdigest())
    save("handbook36",catalog)
    save("trade-scope36", [dict(name=n,trade=r,chapters=[catalog[i] for i in chapters],
        equipment=[s for s in eq.STATIONS if s[0]==r]) for n,r,_,_,chapters in SITES])
    eq.verify("equipment36",eq.plan(nav,trades),nav,trades,save)
    assert roster("audited36") == load("done36-roster")
    assert delivery.counts(delivery.STORE,"game:chest-west") == [(0,"game:flour-spelt",1)]
    print("Installed handbook",len(catalog),"pages")


def do_order(before,stand,label):
    # Select the equipment, then leave both approaches clear before the order.
    delivery.select()
    command("villagepact quern","Selected quern")
    delivery.aim(delivery.STORE,stand)
    worker = before["worker"]
    assert not before["quern"]
    if worker["villagerInventory"] is None:
        # Carrier() creates the native pack on the first delivery request.
        assert not worker["watched"].get("village:delivery") and not worker["watched"].get("village:orders")
    else:
        assert not delivery.cargo(worker)
    left = before["stock"][0][2]
    assert 2 <= left <= 4 and before["stock"] == [(0,"game:grain-spelt",left)]
    assert before["output"] == ([] if left==4 else [(0,"game:flour-spelt",4-left)])
    command("villagepact deliver "+str(worker["id"]),"Delivering one batch")
    after = delivery.watch(label,seconds=90)
    assert after["stock"] == [(0,"game:grain-spelt",left-1)]
    assert after["output"] == [(0,"game:flour-spelt",5-left)]
    assert not after["quern"] and not delivery.cargo(after["worker"])
    assert after["worker"]["watched"]["village:result"] == "deposit completed"
    assert after["worker"]["watched"]["village:delivery"] != worker["watched"].get("village:delivery")
    guard()


def repeat():
    """Order from the store. The worker must get back inside the equipped mill."""
    import trade_equipment as eq
    guard()
    eq.verify("pre-roundtrip",eq.plan(nav,trades),nav,trades,save)
    before = delivery.audit("roundtrip-before")
    assert before["worker"]["watched"]["village:job"] == "done"
    do_order(before,(512068.5,4,512024.5),"roundtrip")
    print("PASS fresh round trip with equipped village")


if __name__ == "__main__":
    assert re.fullmatch("trades36-[a-z0-9]+", sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    {"start": start, "populate": populate, "mill": mill, "equip": equip, "audit": audit, "repeat": repeat}[sys.argv[2]]()

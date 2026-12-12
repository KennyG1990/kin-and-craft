"""After in_game_garden reopen. Read-only queries to the #313 paired editor probe."""
from in_game_trades import h, nav, delivery, world, roster, save, load, trades, sys, re, SITES
import route_probe as probe
from trade_equipment import STATIONS


def stations():
    roles = dict(mill="Miller", smith="Smith", nursery="Botanist", arborist="Arborist",
                 potter="Potter", glass="Glassmaker", delivery="Miller")
    for step in trades.plan():
        if step["at"][1] == 4:  # The chimney is part of the bloomery below.
            yield roles[step["role"]], step["at"], step["code"]
    yield "Miller", delivery.MILL, "game:quern-granite"
    yield "Miller", delivery.SECOND, "game:chest-south"
    for role, x, z, code, _ in STATIONS:
        yield role, (512000+x,4,512000+z), "game:"+code
    for _, role, *_ in SITES[1:]:
        yield role, delivery.STORE, "game:chest-west"


def viable(result):
    for steps in result["faces"].values():
        if re.fullmatch(r"[0-9]+/[0-9]+", steps):
            return True
    return False


def inspect(prefix):
    assert roster(prefix+"-agents")==load("reloaded-roster")
    blocks = {}
    for _, at, code in stations():
        if at in blocks:
            continue
        view = nav.block(at)
        trades.check_identity(view, code)
        assert view.get("inventory") == view["server"].get("inventory"), at
        blocks[at] = dict(at=at, code=code, contents=view.get("inventory"))
    save(prefix+"-blocks",list(blocks.values()))
    return blocks


def run(label):
    name, root, pid = probe.active()
    assert name == load("fixture")["world"] and re.fullmatch("routes[a-z0-9]+", label)
    assert not any(h.OUT.glob(label+"*"))
    before = inspect(label+"-before")
    live = [e for e in load(label+"-before-agents-entities")["server"]
            if e["code"].startswith("villagersample:resident-")]
    residents = {e["watched"]["village:trade"]: (e["id"],e["watched"]["village:identity"]) for e in live}
    assert set(residents) == {r for _, r, *_ in SITES}
    folder = root/"RouteProbe"
    if not folder.exists():
        assert probe.join() == pid
    else:
        assert (folder/"Routes.cs").read_text() == probe.SOURCE.replace("@WORLD@",name)
    mid, key = residents["Miller"]
    probe.measure(pid,mid,residents["Botanist"][1],delivery.STORE,"game:chest-west","actor")
    probe.measure(pid,mid,key,delivery.STORE,"game:quern-granite","site")
    results = []
    for role, at, code in stations():
        actor, identity = residents[role]
        row = probe.measure(pid,actor,identity,at,code)
        row.update(trade=role,identity=identity,at=at,code=code,round_trip=viable(row))
        results.append(row)
        if not row["round_trip"]:
            print("No direct return route",role,at,code,row["faces"],flush=True)
    save(label, results)
    assert len({(r["trade"],r["at"]) for r in results})==len(results)
    assert any("blocked" in r["faces"].values() for r in results)
    assert any(r["round_trip"] for r in results)
    assert before == inspect(label+"-after")
    assert probe.active()==(name,root,pid) and not h.api("failures")["failures"]
    print("Checked",len(residents),"residents",len(before),"targets",len(results),"path pairs",
          sum(r["round_trip"] for r in results),"with a native path in both directions",pid)


if __name__=="__main__":
    assert re.fullmatch("trades36-[a-z0-9]+",sys.argv[1])
    world.select("run/paired/"+sys.argv[1])
    run(sys.argv[2])

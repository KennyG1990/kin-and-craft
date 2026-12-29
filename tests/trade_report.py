"""Local evidence sheet for one isolated populated trial with linen and optional boards."""
from html import escape
import json
from pathlib import Path
import sys

from handbook_audit import audit
from trade_receipts import check


def housing(read, roster):
    import re
    from housing_fixture import ORIGINAL, BASE, plan
    from trade_sites import SITES
    grants = read("restored-grants")
    assert grants == read("occupied-grants") and set(grants)==set(roster)
    assert len(grants)==len({r[5] for r in grants.values()})==len({r[6] for r in grants.values()})==30
    beds = read("restored-beds")
    assert read("built-beds")==read("occupied-beds")==beds and len({tuple(b[:3]) for b in beds})==len(beds)==60
    blocks = {tuple(b[:3]):b[3] for b in beds}
    paths = read("bed-paths")
    assert len(paths)==30 and {r["name"] for r in paths}==set(roster)
    records = {"Orin":("employ36","mill"), "Nell":("garden-ticket","garden"),
               "Elsa":("weaver-ticket","weave"), "Nico":("carpenter-ticket","carpentry")}
    expected = {k:(BASE+x,4,BASE+z,f) for k,(x,z,f) in ORIGINAL.items()}
    for i,(name,bed) in enumerate(zip([n for n,*_ in SITES if n not in ORIGINAL],plan()[1],strict=True)):
        expected[name] = bed
        records[name] = (f"lodging{i}-ticket","home")
    result = {}
    for r in paths:
        name = r["name"]
        identity,duty,x,y,z,ticket,token = grants[name]
        key,right = records[name]
        assert read(key)==dict(person=identity,duty=right,ticket=ticket) and right==duty
        assert roster[name]["village:identity"]==identity and re.fullmatch("[a-f0-9]{64}",token)
        a,b,c,face = expected[name]
        assert tuple(map(int,(x,y,z)))==(a,b,c)==tuple(r["position"])
        dx,dz = dict(south=(0,1),north=(0,-1),east=(1,0),west=(-1,0))[face]
        assert blocks[a,b,c]=="game:bed-wood-head-"+face and blocks[a+dx,b,c+dz]=="game:bed-wood-feet-"+face
        assert r["roundtrip"] and any(re.fullmatch("[0-9]+/[0-9]+",v) for v in r["paths"]["faces"].values())
        label = "Housing only" if duty=="home" else "Work and lodging"
        result[name] = f'{label}<br><small>Bed {a}, {b}, {c}</small>'
    return result


# Each entry names one outstanding check. More prerequisites may be required.
NEXT = {
    "Miller": (22,"Compare the timed quern adapter with native grinding and exercise changing stock."),
    "Botanist": (24,"Observe germination and survival over game days."),
    "Smith": (23,"Heat stock in the forge and verify anvil work, assembly and tool wear."),
    "Arborist": (25,"Identify a permitted tree and collect the actual timber drops."),
    "Potter": (26,"Form a bowl and establish a usable pit kiln."),
    "Glassmaker": (27,"Verify furnace loading, fuel and the completed glass batch."),
    "Cook": (39,"Cook a valid meal in the pot and transfer servings."),
    "Charcoal burner": (43,"Establish a sealed charcoal pit away from occupied buildings."),
    "Farmer": (41,"Prepare and water a plot and measure crop progress."),
    "Preserver": (40,"Stock a compatible food and verify preservation over time."),
    "Herdsman": (41,"Introduce animals and check a real feeding cycle."),
    "Panner": (42,"Supply a suitable sediment and water and verify yield."),
    "Smelter": (43,"Supply ore and verify the crucible, pour and casting."),
    "Prospector": (42,"Check a known deposit in representative terrain."),
    "Millwright": (44,"Build and connect a working power source and load."),
    "Steelmaker": (43,"Verify a complete cementation furnace and processing cycle."),
    "Coke burner": (43,"Build and load a working coke oven."),
    "Cheesemaker": (40,"Verify milk volumes and curd processing."),
    "Orchardist": (41,"Establish viable fruit tree stock and check growth."),
    "Brewer": (40,"Install the press and verify liquid transfer and fermentation."),
    "Dyer": (40,"Verify dye preparation and a measured fabric batch."),
    "Tanner": (40,"Stock a hide and measure the stages through to leather."),
    "Shipwright": (44,"Test the assembly footprint and completed craft on water."),
    "Stablehand": (41,"Check care of a live animal in suitable housing."),
    "Fisher": (42,"Verify a usable fishing spot and landed catch."),
    "Stone knapper": (44,"Complete one noncombat tool head using registered knapping rules."),
    "Baker": (39,"Supply flour and water, mix dough and bake a loaf."),
    "Weaver": (44,"Challenge changed inventory mid-batch and resume after interruption."),
    "Carpenter": (44,"Supply timber and verify boards and actual saw wear."),
    "Beekeeper": (41,"Establish a live colony and measure production.")
}


def build(path, label):
    import re
    assert __debug__ and re.fullmatch("routes[a-z0-9]+",label)
    run = Path(path).resolve(strict=True)
    sawn = (run/"carpenter-ticket.json").exists()
    check(run, woven=True, sawn=sawn)
    audit(run)
    def read(key):
        return json.loads((run/(key+".json")).read_bytes())
    roster = read("reloaded-roster")
    lodging = housing(read,roster) if (run/"housing-join.json").exists() else {}
    roles = read("handbook-audit")["roles"]
    routes = read(label)
    assert len(routes)==83 and len({(r["trade"],tuple(r["at"])) for r in routes})==83
    assert len({tuple(r["at"]) for r in routes})==54
    for row in routes:
        assert set(row["faces"])=={"north","east","south","west"}
        assert row["round_trip"]==any(re.fullmatch(r"[0-9]+/[0-9]+",v) for v in row["faces"].values())
    assert read(label+"-before-blocks")==read(label+"-after-blocks")
    assert read(label+"-before-agents-roster")==read(label+"-after-agents-roster")==roster
    assert {r["trade"] for r in roles}==set(NEXT)=={r["trade"] for r in routes}
    proof = {"Miller":"Two deliveries of spelt flour using a timed quern adapter.",
             "Botanist":"One oak planted from seed. Still at seed stage on reload.",
             "Weaver":"16 flax fibers to four twine to one plain linen in the supply chest."}
    if sawn:
        proof["Carpenter"] = "One oak log to 12 boards. Saw durability fell from 250 to 249."
    rows = []
    for r in sorted(roles,key=lambda r:r["trade"]):
        name,role = r["resident"], r["trade"]
        actor = roster[name]
        pairs = [p for p in routes if p["trade"]==role]
        assert actor["village:trade"]==role
        assert all(p["identity"]==actor["village:identity"] for p in pairs)
        counts = str(sum(p["round_trip"] for p in pairs))+" / "+str(len(pairs))
        issue, gap = NEXT[role]
        if sawn and role=="Carpenter":
            issue, gap = 51, "Challenge a changed saw during work and verify interruption recovery."
        link = f"https://github.com/KennyG1990/kin-and-craft/issues/{issue}"
        stock = ", ".join(r["seen_at_setup"])
        pages = ", ".join(map(str,r["chapters"])) or "Grid or item data"
        residence = "<br>"+lodging[name] if lodging else ""
        rows.append(f'<tr><td><b>{escape(role)}</b><br>{escape(name)}{residence}</td><td>{pages}</td>'
                    f'<td>{escape(stock)}</td><td>{counts}</td><td data-proof="{int(role in proof)}">'
                    f'{proof.get(role,"No completed order")}</td><td>{gap} <a href="{link}">#{issue}</a></td></tr>')
    report = """<!doctype html><meta charset=utf-8><title>Oak village trial</title>
<style>body{font:16px/1.45 system-ui;margin:3%;color:#1b332f}table{border-collapse:collapse}
th,td{padding:10px;vertical-align:top;text-align:left;border-bottom:1px solid #ccd8d3}
th{background:#183a36;color:white;position:sticky;top:0}tr:nth-child(even){background:#f4f7f6}
td[data-proof="1"]{background:#d8f1e1}a{color:#00615c}p{max-width:90ch}</style>
<h1>Oak village · 30 residents</h1>
@LODGING@
<p>@COUNT@ residents completed specific orders after setup. The other @LEFT@ have no completed order in this run.
No profession has passed its full handbook and interruption checks. The roster is a test selection.</p>
<p>Stock lists observed types at setup. Shared storage and the later quern are separate.
Paths count targets with at least one round trip in the native pathfinder from the resident's current
position, including a shared store. They do not prove the resident walked that route.</p>
<table><thead><tr><th>Trade</th><th>Handbook chapters</th><th>Initial equipment and supplies</th>
<th>Paths</th><th>Observed result</th><th>Next check</th></tr></thead><tbody>"""
    target = run/"professions.html"
    report = report.replace("@COUNT@",str(len(proof))).replace("@LEFT@",str(len(roles)-len(proof)))
    report = report.replace("@LODGING@", "<p>All 30 residents retained distinct beds after reload. "
        "26 accepted housing only. Four agreed to work. The pathfinder found routes to the beds "
        "and back. Sleeping and traffic at shift change remain untested.</p>" if lodging else "")
    target.write_text(report+"".join(rows)+"</tbody></table>",encoding="utf-8")
    print(target)


if __name__=="__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    build(*sys.argv[1:])

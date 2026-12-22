"""#98. Offline scheduler contract. Host outcomes below are test inputs, never game proof."""
from pathlib import Path
import hashlib
import json
import re
from tempfile import TemporaryDirectory

from host_autonomy import ENGINE, MANIFEST, SAVE, exchange, exchange_rows
from day_capabilities import advance

ACTOR = "npc/bera"
TICKET = "smith-day"
SUBJECT = "ticket/" + TICKET
STATUS = ("autonomyStatus", dict(actorId=ACTOR))
ORDER = ("orderStatus", dict(orderId=TICKET))


def setup(origin):
    # Read the production transition table. Only the simulation chooses each next step.
    source = (Path(__file__).resolve().parents[1] / "Villagers/SmithOrder.cs").read_text(encoding="utf8")
    entries = re.findall(r'\("(\w+)","(\w+)","(\w+)"\)', source.split("SmithOps = {")[1].split("};")[0])
    assert len(entries) == 7
    sites = sorted({site for _, _, site in entries} | {"home", "store", "start"})
    yield "bindActor", dict(actorId=ACTOR, hostKey="resident/bera", kind="villager")
    for name, level, weight in [("energy", 90, 3), ("order", 0, 1)]:
        yield "defineNeed", dict(needId=name, capacity=100, decay=0, weight=weight)
        yield "addNeed", dict(actorId=ACTOR, needId=name, level=level)
    yield "defineResource", dict(resourceId="bed", capacity=1)
    yield "defineAction", dict(actionId="rest", version=1, resourceId="bed", units=1, duration=2,
                               effects=[dict(needId="energy", delta=40)])
    yield "supplyTarget", dict(targetId="bed", resourceId="bed", revision=1, units=1)
    yield "setupAutonomy", dict(execution="host", retention=512, sites=[
        dict(siteId=s, neighbors=[n for n in sites if n != s], targets=["bed"] if s == "home" else [])
        for s in sites])
    yield "enrollActor", dict(actorId=ACTOR, home=origin)
    yield "setCommitment", dict(actorId=ACTOR, authority="agreement", goalId="night", revision=1,
                                actionId="rest", targetId="bed", start=6, end=12, importance=80, urgency=20)
    yield "reportDirection", dict(actorId=ACTOR, goalId="night", goalRevision=1, revision=1,
                                  tick=0, until=12, siteId="home", targetId="bed", source="agreement", basis="reported")
    yield "defineProcedure", dict(id="smithing", version=1, operations=[
        dict(id=op, input=op, output=result, duration=1, tool=site) for op, result, site in entries])
    yield "openOrder", dict(orderId=TICKET, actorId=ACTOR, subjectId=SUBJECT, quantity=1,
                            procedureId="smithing", version=1, condition="gather", final="deposit",
                            destination="store", authority="agreement", source="server", deadline=96, importance=20)
    for site in sites:
        if site == "home":
            continue
        yield "reportFacility", dict(actorId=ACTOR, siteId=site, source="server", revision=1, tick=0,
                                     access=True, accepting=site == "store",
                                     tools=[] if site in ("start", "store") else [site])


def trial(root, origin):
    (root / "config.json").write_text(json.dumps(MANIFEST), encoding="utf8")
    exchange(root, *setup(origin), SAVE)
    operations, rests, tokens = [], [], set()
    for batch in range(1, 32):
        page, status, order, _ = exchange(root, advance(batch, 36), STATUS, ORDER, SAVE)
        actor = status["actor"]
        assert actor["waiting"] and actor["profile"]["actorId"] == ACTOR
        assert order["holder"] == ACTOR and order["order"]["subjectId"] == SUBJECT
        step = actor["step"]
        assert step["token"] not in tokens
        tokens.add(step["token"])
        print(origin, page["tick"], actor["place"], step["purpose"], step["destination"], order["condition"])
        data = dict(actorId=ACTOR, token=step["token"], success=True)
        purpose = step["purpose"]
        if purpose in ("operate", "deliver"):
            work = step["work"]
            assert work["orderId"] == TICKET and work["subjectId"] == SUBJECT and work["quantity"] == 1
            assert work["input"] == order["condition"] and actor["place"] == step["destination"]
            data["work"] = dict(orderId=TICKET, subjectId=SUBJECT, quantity=1, siteId=actor["place"],
                                source="server", condition=work["output"])
            if purpose == "operate":
                operations.append((work["operation"], actor["place"]))
            else:
                assert actor["place"] == "store" and work["output"] == "deposit"
                # Neither a different batch nor a different actor can settle this delivery.
                wrong = data | {"work": data["work"] | {"orderId": "stale"}}
                rows = exchange_rows(root, MANIFEST["world"], ("respondAutonomy",wrong),
                                     ("respondAutonomy",data | {"actorId": "npc/other"}), STATUS, ORDER)
                assert not rows[0]["ok"] and not rows[1]["ok"]
                assert rows[2]["result"] == status and rows[3]["result"] == order
        elif purpose == "act":
            assert step["actionId"] == "rest" and step["targetId"] == "bed" and actor["place"] == "home"
            assert 6 <= actor["choice"]["tick"] < page["tick"] <= 12
            assert 0 < order["completed"] < 7
            rests.append(page["tick"])
        else:
            assert purpose == "seek" and step["destination"] != actor["place"]

        # Each exchange reconnects from disk. Reject duplicate effects even across the new process.
        response = ("respondAutonomy", data)
        before, receipt, after, replay, unchanged, _ = exchange(root, STATUS, response, ORDER, response, ORDER, SAVE)
        assert before == status and receipt == replay and after == unchanged
        assert receipt["actorId"] == ACTOR and receipt["step"]["token"] == step["token"]
        assert receipt["kind"] == dict(seek="arrived", operate="processed", act="completed", deliver="delivered")[purpose]
        if purpose == "act":
            assert after["completed"] == order["completed"] and after["condition"] == order["condition"]
            assert exchange(root, response, ORDER) == [receipt, after]
        if purpose == "deliver":
            assert after["status"] == "delivered" and after["completed"] == 7
            assert exchange(root, response, ORDER) == [receipt, after]
            break
    else:
        raise AssertionError("no delivery")
    assert operations == [("gather","yard"), ("smelt","fire"), ("cast","mold"), ("equip","bench"),
                          ("heat","forge"), ("shape","anvil"), ("haft","bench")]
    print("Confirmed seven operations and one delivery. Scheduled rest ticks", rests)
    return len(rests) == 1


def lead(root, origin, assigned, accepting):
    # Two sites, one action window. A one-tick detour would make a first visit too late.
    (root / "config.json").write_text(json.dumps(MANIFEST), encoding="utf8")
    requests = []
    for op, args in setup(origin):
        if op == "setCommitment":
            args.update(start=0, end=3)
        if op == "reportDirection":
            args.update(until=3)
        if op == "setupAutonomy":
            args.update(sites=[dict(siteId="start", neighbors=["home"], targets=[]),
                               dict(siteId="home", neighbors=["start"], targets=["bed"])])
        if op == "defineProcedure":
            break
        requests.append((op,args))
    if assigned:
        requests.extend([
            ("defineProcedure", dict(id="work", version=1, operations=[
                dict(id="process", input="raw", output="ready", duration=1, tool="tool")])),
            ("openOrder", dict(orderId=TICKET, actorId=ACTOR, subjectId=SUBJECT, quantity=1,
                               procedureId="work", version=1, condition="raw", final="ready", destination="start",
                               authority="agreement", source="server", deadline=96, importance=1)),
            ("reportFacility", dict(actorId=ACTOR, siteId="start", source="server", revision=1,
                                    tick=0, access=True, accepting=True, tools=["tool"]))])
    if accepting is not None:
        requests.append(("reportFacility", dict(actorId=ACTOR, siteId="home", source="server", revision=1,
                                                tick=0, access=True, accepting=accepting, tools=[])))
    actor = exchange(root, *requests, advance(1,3), STATUS, SAVE)[-2]["actor"]
    print(origin, "order", assigned, "accepting", accepting, actor["choice"])
    if origin == "start":
        return actor["step"]["purpose"] == "seek" and actor["step"]["destination"] == "home"
    return actor["step"].get("actionId") == "rest"


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case", choices=["familiar", "unvisited", "lead", "acceptance"])
    name = parser.parse_args().case
    print("SocietySim.dll", hashlib.sha256((ENGINE / "SocietySim.dll").read_bytes()).hexdigest())
    with TemporaryDirectory() as folder:
        if name in ("familiar", "unvisited"):
            assert trial(Path(folder), "home" if name == "familiar" else "start"), "missed scheduled rest"
        elif name == "lead":
            with TemporaryDirectory() as control:
                assert lead(Path(control), "start", False, None)
            assert lead(Path(folder), "start", True, None), "society-sim #84"
        else:
            with TemporaryDirectory() as control:
                assert lead(Path(control), "home", False, True)
            assert lead(Path(folder), "home", False, False), "society-sim #85"
    print("PASS", name)

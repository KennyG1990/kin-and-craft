"""Public CLI regressions for society-sim #68 and #69. No actual game actions here."""
import hashlib
import json
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

from host_autonomy import ACTOR, ENGINE, MANIFEST, SAVE, STATUS, exchange


def start(root):
    (root / "config.json").write_text(json.dumps(MANIFEST), encoding="utf-8")


def advance(batch, until):
    return "advanceAutonomy", dict(batch=batch, until=until, budget=128, contextId="probe")


def locations(guided):
    yield "bindActor", dict(actorId=ACTOR, hostKey="resident/orin", kind="villager")
    for need, level, weight in [("task", 0, 1), ("energy", 90, 3)]:
        yield "defineNeed", dict(needId=need, capacity=100, decay=0, weight=weight)
        yield "addNeed", dict(actorId=ACTOR, needId=need, level=level)
    for verb, effects in [("mill", {"task": 100, "energy": -8}), ("rest", {"energy": 40})]:
        yield "defineResource", dict(resourceId=verb, capacity=10)
        yield "defineAction", dict(actionId=verb, version=1, resourceId=verb, units=1, duration=2,
                                   effects=[dict(needId=k, delta=v) for k, v in effects.items()])
        yield "supplyTarget", dict(targetId=verb, resourceId=verb, units=10, revision=1)
    yield "setupAutonomy", dict(execution="host", sites=[
        dict(siteId="shop", neighbors=["room"], targets=["mill"]),
        dict(siteId="room", neighbors=["shop"], targets=["rest"])])
    yield "enrollActor", dict(actorId=ACTOR, home="shop")
    for verb, hour in [("mill", 0), ("rest", 6)]:
        yield "setCommitment", dict(actorId=ACTOR, authority="village", goalId=verb, revision=1,
                                    actionId=verb, targetId=verb, start=hour, end=hour+6,
                                    period=12, importance=80, urgency=20)
    if guided:
        yield "reportDirection", dict(actorId=ACTOR, goalId="rest", goalRevision=1, revision=1,
                                      tick=0, until=30, siteId="room", targetId="rest",
                                      source="village", basis="reported")


def schedule(root, guided, block=False):
    start(root)
    exchange(root, *locations(guided), SAVE)
    done, walks = [], []
    for batch in range(1, 50):
        page, status, _ = exchange(root, advance(batch, 29), STATUS, SAVE)
        actor = status["actor"]
        if not actor["waiting"]:
            assert page["caughtUp"]
            break
        step = actor["step"]
        walking = "actionId" not in step
        if walking:
            assert actor["place"] != step["destination"]
            walks.append((step["destination"], page["tick"], step["purpose"]))
        result = ("respondAutonomy", dict(actorId=ACTOR, token=step["token"], success=not (walking and block)))
        before, receipt, after, _ = exchange(root, STATUS, result, STATUS, SAVE)
        assert before == status and exchange(root, result, STATUS) == [receipt, after]
        if walking and block:
            assert receipt["kind"] == "blocked" and after["actor"]["place"] == "shop"
            assert done == [("mill", 2)] and walks[0][:2] == ("room", 6)
            print("PASS blocked walk, still at shop. No arrival or rest")
            return
        if walking:
            assert receipt["kind"] == "arrived" and after["actor"]["place"] == step["destination"]
        else:
            assert receipt["kind"] == "completed"
            done.append((step["actionId"], receipt["tick"]))
    else:
        raise AssertionError("Did not reach end of day")
    print("reported" if guided else "unfamiliar", done, walks, flush=True)
    # Somebody without directions looks for the place in time, and also rests in every window (society-sim #382).
    assert not block and done == [("mill", 2), ("rest", 8 if guided else 9), ("mill", 14), ("rest", 20 if guided else 21), ("mill", 26)]
    assert walks[0] == (("room", 6, "seek") if guided else ("room", 7, "explore"))


def help_case(root, case):
    start(root)
    peer = "npc/neighbor"
    requests = [
        ("defineNeed", dict(needId="energy", capacity=100, decay=0)),
        ("defineResource", dict(resourceId="bed", capacity=1)),
        ("defineAction", dict(actionId="rest", version=1, resourceId="bed", units=1, duration=1,
                              effects=[dict(needId="energy", delta=60)])),
        ("setupAutonomy", dict(execution="host", sites=[
            dict(siteId="room", neighbors=[], targets=["bed", "desk"]),
            dict(siteId="away", neighbors=[], targets=[])]))]
    for who, level in [(ACTOR, 15), (peer, 100)]:
        requests.extend([
            ("bindActor", dict(actorId=who, hostKey=who, kind="villager", tags=["helper"] if who == peer else [])),
            ("addNeed", dict(actorId=who, needId="energy", level=level)),
            ("enrollActor", dict(actorId=who, home="away" if who == peer and case == "remote" else "room"))])
    if case == "busy":
        requests.extend([
            ("defineNeed", dict(needId="task", capacity=100, decay=0)),
            ("addNeed", dict(actorId=peer, needId="task", level=0)),
            ("defineResource", dict(resourceId="desk", capacity=1)),
            ("defineAction", dict(actionId="record", version=1, resourceId="desk", units=1, duration=5,
                                  requiredTag="helper", effects=[dict(needId="task", delta=100)])),
            ("supplyTarget", dict(targetId="desk", resourceId="desk", revision=1, units=1))])
    policy = ("setHelpPolicy", dict(actorId=ACTOR, revision=1, tick=0, until=12, needId="energy",
                                    below=40, delay=2, outcome="lodging",
                                    contacts=[dict(actorId=peer, outcome="lodging", permitted=case != "denied")]))
    read = ("helpIntent", dict(actorId=ACTOR))
    check = ("behaviorStatus", dict(actorId=ACTOR))
    early, _, pending, _ = exchange(root, *requests, policy, advance(1, 1), read, advance(2, 2), read, SAVE)[-4:]
    assert not early.get("intent") and exchange(root, read)[0] == pending
    if case in ("remote", "denied", "busy"):
        assert not pending.get("intent")
        if case == "busy":
            view = exchange(root, ("autonomyStatus", dict(actorId=peer)))[0]
            assert view["actor"]["step"]["actionId"] == "record"
        print("PASS silent for", case)
        return
    signal = pending["intent"]
    assert signal["recipient"] == peer and signal["actorId"] == ACTOR and signal["outcome"] == "lodging"
    if case == "revoked":
        revoke = ("setHelpPolicy", dict(policy[1], revision=2, tick=2, contacts=[]))
        changed, now, _ = exchange(root, revoke, read, SAVE)
        assert changed["applied"] and not now.get("intent") and not exchange(root, read)[0].get("intent")
        print("PASS permission withdrawn before delivery")
        return
    assert set(signal) == {"actorId", "episodeId", "revision", "recipient", "reason", "urgency", "outcome", "evidence"}
    key = {k: signal[k] for k in ("actorId", "episodeId", "revision", "recipient")}
    receipt = ("respondHelp", dict(**key, tick=2, result=case))
    assert exchange(root, receipt, SAVE)[0]["applied"]
    replay, silent, levels = exchange(root, receipt, read, check)
    assert not replay["applied"] and not silent.get("intent") and levels["levels"][0]["level"] == 15
    stock = ("supplyTarget", dict(targetId="bed", resourceId="bed", units=1, revision=1))
    state, before, _ = exchange(root, stock, advance(3, 5), STATUS, check, SAVE)[-3:]
    assert before["levels"][0]["level"] == 15 and state["actor"]["waiting"]
    step = state["actor"]["step"]
    assert step["actionId"] == "rest"
    accept = ("respondAutonomy", dict(actorId=ACTOR, token=step["token"], success=True))
    after, state, _ = exchange(root, accept, advance(4, 6), check, STATUS, SAVE)[-3:]
    assert after["levels"][0]["level"] == 75 and state["actor"]["help"]["state"] == "resolved"
    print("PASS", case, "replay, no relief until host receipt")


if __name__ == "__main__":
    if not __debug__ or sys.argv[1:] not in ([], ["--baseline"]):
        raise RuntimeError("Run without -O, optionally with --baseline for the old engine")
    print("SocietySim.dll", hashlib.sha256((ENGINE / "SocietySim.dll").read_bytes()).hexdigest())
    with TemporaryDirectory() as folder:
        schedule(Path(folder), False)
    if "--baseline" not in sys.argv:
        for blocked in (True, False):
            with TemporaryDirectory() as folder:
                schedule(Path(folder), True, blocked)
        for mode in ("denied", "remote", "busy", "revoked", "deferred", "delivered"):
            with TemporaryDirectory() as folder:
                help_case(Path(folder), mode)

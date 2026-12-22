"""Offline Society Sim contract. Never opens a game save or runs a game action."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ENGINE = Path(os.environ["VILLAGE_SOCIETY_HOME"]).resolve(strict=True) / "engine"
ACTOR = "npc/orin"
MANIFEST = dict(version=1, world="probe", provides=["actorIds", "opportunities", "actionOutcomes"],
                enable=["identity", "behavior"])


def exchange_rows(root, world, *requests):
    # Deliberately reopen at every checkpoint. No process-local state between calls.
    lines = [json.dumps(dict(id=i, op=op, data=data)) for i, (op, data) in enumerate(requests, 1)]
    env = dict(os.environ, SOCIETYSIM_ALLOW_METERED_PLAYER2="0")
    for name in ("PLAYER2_API_KEY", "OPENROUTER_API_KEY"):
        env.pop(name, None)
    result = subprocess.run([ENGINE / "SocietySim.Cli.exe", "connect", "config.json", "world.sim"],
                            input="\n".join(lines) + "\n", cwd=root, env=env, capture_output=True,
                            encoding="utf-8", timeout=15, check=True)
    hello, *rows = map(json.loads, result.stdout.splitlines())
    assert hello["ready"] and hello["world"] == world
    assert len(rows) == len(requests)
    assert all(row["id"] == i for i, row in enumerate(rows, 1))
    return rows


def exchange(root, *requests):
    rows = exchange_rows(root, MANIFEST["world"], *requests)
    for i, row in enumerate(rows, 1):
        assert row["ok"], (requests[i-1], row)
    return [row["result"] for row in rows]


STATUS = ("autonomyStatus", dict(actorId=ACTOR))
SAVE = ("save", {})


def advance(batch):
    return "advanceAutonomy", dict(batch=batch, until=24, budget=32, contextId="test")


def setup(energy):
    yield "bindActor", dict(actorId=ACTOR, hostKey="resident/orin", kind="villager")
    for need, level, weight in [("energy", energy, 3), ("task", 0, 1)]:
        yield "defineNeed", dict(needId=need, capacity=100, decay=0, weight=weight)
        yield "addNeed", dict(actorId=ACTOR, needId=need, level=level)
    # These are grants for a single attempt, never a duplicate of a game item.
    for verb, effects in [("rest", {"energy": 40}), ("mill", {"task": 100, "energy": -8})]:
        permit = "permit/" + verb
        yield "defineResource", dict(resourceId=permit, capacity=1)
        yield "defineAction", dict(actionId=verb, version=1, resourceId=permit, units=1, duration=2,
                                   effects=[dict(needId=k, delta=v) for k, v in effects.items()])
        yield "supplyTarget", dict(targetId=verb, resourceId=permit, revision=1, units=1)
    yield "setupAutonomy", dict(execution="host", sites=[
        dict(siteId="yard", neighbors=["room"], targets=[]),
        dict(siteId="room", neighbors=["yard"], targets=["rest", "mill"])])
    yield "enrollActor", dict(actorId=ACTOR, home="yard")


def reply(step, success):
    return "respondAutonomy", dict(actorId=ACTOR, token=step["token"], success=success)


def check(energy, expected, success, after):
    with TemporaryDirectory() as folder:
        root = Path(folder)
        (root / "config.json").write_text(json.dumps(MANIFEST), encoding="utf-8")
        first = exchange(root, *setup(energy), advance(1), STATUS, SAVE)[-2]["actor"]
        assert first["waiting"] and first["place"] == "yard"
        assert first["step"]["purpose"] == "explore" and first["step"]["destination"] == "room"
        receipt, _, current, _ = exchange(root, reply(first["step"], True), advance(2), STATUS, SAVE)
        assert receipt["kind"] == "arrived" and current["actor"]["place"] == "room"
        assert current["actor"]["waiting"] and current["actor"]["profile"]["actorId"] == ACTOR
        step = current["actor"]["step"]
        assert step["actionId"] == expected and step["targetId"] == expected
        status = ("behaviorStatus", dict(actorId=ACTOR, targetId=step["actionId"]))
        result = exchange(root, STATUS, reply(step, success), status, SAVE)
        assert result[0]["actor"]["step"] == step
        assert result[1]["kind"] == ("completed" if success else "declined")
        assert result[1]["actorId"] == ACTOR and result[1]["step"]["token"] == step["token"]
        assert result[2]["stock"]["units"] == int(not success) and result[2]["stock"]["reserved"] == 0
        levels = {item["needId"]: item["level"] for item in result[2]["levels"]}
        assert levels == after, levels
        assert exchange(root, reply(step, success), status) == result[1:3]
        print(f"PASS energy {energy}, arrived, {expected} {result[1]['kind']}, {levels}, replay unchanged")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    print("SocietySim.dll", hashlib.sha256((ENGINE / "SocietySim.dll").read_bytes()).hexdigest())
    check(90, "mill", True, dict(energy=82, task=100))
    check(10, "rest", True, dict(energy=50, task=0))
    check(90, "mill", False, dict(energy=90, task=0))

"""Replay a recorded doorway stop against a scratch copy of the paired day."""
import hashlib
import json
import math
from pathlib import Path
import re
import sys
from tempfile import TemporaryDirectory

from host_autonomy import ENGINE, exchange_rows


def replay(directory):
    def read(label):
        return json.loads((directory / (label + ".json")).read_bytes())

    world = read("timeline")
    assert re.fullmatch("[A-F0-9]{24}", world)
    day = ENGINE.parent / "days" / world
    before = read("stopped")
    mark = before["mark"]
    assert mark == read("reopened")["mark"]
    assert re.fullmatch("[A-F0-9]{64}", mark["Digest"])
    original = day / (mark["Digest"] + ".checkpoint")
    data = original.read_bytes()
    assert hashlib.sha256(data).hexdigest().upper() == mark["Digest"]
    manifest = json.loads((day / "day-v1.json").read_bytes())
    assert manifest["world"] == world and set(manifest["enable"]) == {"identity", "behavior", "memory"}
    actor, peer = before["actors"]
    trip = actor["step"]
    assert trip["contextId"] == mark["Context"] and "actionId" not in trip
    assert all(not g["rule"]["active"] for g in actor["goals"])
    log = read("events-interrupt")
    assert log["world"] == read("fixture")["world"]
    entry, = log["events"]
    door = read("hall")["at"]
    assert entry["token"] == trip["token"] and entry["phase"] == "entry" and entry["opened"]
    assert entry["door"] == door
    for label in ("stopped", "reopened", "settled"):
        resident = read(label)["residents"][0]
        assert resident["activity"] == "Agreement ended" and list(map(math.floor, resident["pos"])) == door
        assert resident["orders"] == "0" and resident["stock"] == [["game:grain-spelt", 2], [None, 0]]
    settled = read("settled")["actors"][0]
    assert settled["lastResult"]["kind"] == "blocked" and settled["place"] == actor["place"]
    assert settled["lastResult"]["step"]["token"] == trip["token"]
    print("BASELINE engine kept the origin while the game recorded the doorway")
    site = "door/" + "/".join(map(str, door))
    stop = dict(world=world, actorId=actor["profile"]["actorId"], eventId="stop/" + trip["token"],
                token=trip["token"], origin=actor["place"], destination=trip["destination"],
                revision=0, mapRevision=3, tick=mark["Tick"], siteId=site, reason="accessEnded")
    statuses = [("autonomyStatus", dict(actorId=a["profile"]["actorId"])) for a in (actor, peer)]

    with TemporaryDirectory() as tmp:
        root = Path(tmp)
        (root / "world.sim").write_bytes(data)
        (root / "config.json").write_text(json.dumps(manifest), encoding="utf-8")

        edits = [("reviseHabitat", dict(revision=1, kind="add", siteId=site)),
                 ("reviseHabitat", dict(revision=2, kind="connect", siteId=stop["origin"], other=site, cost=1)),
                 ("reviseHabitat", dict(revision=3, kind="connect", siteId=site, other=stop["destination"], cost=1))]
        rows = exchange_rows(root, world, *statuses, *edits, ("stopJourney", stop), ("save", {}))
        assert all(r["ok"] for r in rows), [r for r in rows if not r["ok"]]
        assert [r["result"]["actor"] for r in rows[:2]] == [actor, peer]
        assert all(r["result"]["applied"] for r in rows[2:-1])
        retry, conflict, first, second = exchange_rows(
            root, world, ("stopJourney", stop), ("stopJourney", dict(stop, reason="different")), *statuses)
        assert retry["ok"] and not retry["result"]["applied"] and not conflict["ok"]
        changed = first["result"]["actor"]
        assert changed["place"] == site and changed["lastResult"]["kind"] == "stopped"
        assert changed["lastStop"]["token"] == trip["token"] and "step" not in changed
        assert changed["goals"] == actor["goals"] and second["result"]["actor"] == peer
        assert first["result"]["tick"] == mark["Tick"] and original.read_bytes() == data
        print("PASS copy reopened at doorway, peer unchanged, duplicate ignored, conflict rejected")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Enable assertions")
    replay(Path(sys.argv[1]))

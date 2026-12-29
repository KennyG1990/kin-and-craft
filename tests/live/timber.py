"""Live trial: found a village, hire an arborist, fell a tree, save, reopen, and go back to an older save.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/timber.py run/local-01/engine

Every step of this order goes through the shared simulation record, so the record shows whether the
simulation went back with the world.
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait

# The flat test world has three layers, so the first free block is at height 3. Site.cs uses the same places.
TOOLS, STORE, BED, TREE = (512061, 3, 512017), (512068, 3, 512017), (512064, 3, 512021), (512064, 3, 512014)
STAND = (512064.5, 3, 512018.5)
PERSON = "kinandcraft:resident-ivo"
STEPS = ["walk", "equip", "walk", "fell", "collect", "walk", "stow_tool", "walk", "deposit"]
RECEIPT = re.compile(r"Village Society Sim receipt (\w+) (\w+) (\w+)")


def entity(s, who):
    """A villager by their code, or by (code, id) where several have the same."""
    code, person = who if isinstance(who, tuple) else (who, None)
    found = [e for e in s.api("entities?code=" + code)["server"] if person in (None, e["id"])]
    assert len(found) == 1 and found[0]["alive"], found
    return found[0]


def resident(s, who):
    found = entity(s, who)
    return found["id"], {k.removeprefix("village:"): v for k, v in found["watched"].items()}


def beside(s, who, east=2, south=3):
    """The player stands a few steps from the villager and looks at them."""
    at = entity(s, who)
    s.aim((at["x"], at["y"] + 1, at["z"]), (at["x"] + east, at["y"], at["z"] + south))


def picture(s, who, name):
    beside(s, who)
    s.photo(name)


def ivo(s):
    return resident(s, PERSON)


def logs(s):
    view = s.api("block?x={}&y={}&z={}".format(*STORE))
    return sum(slot["count"] for slot in view["server"]["inventory"]["slots"] if slot["code"] == "game:log-placed-pine-ud")


def standing(s):
    return s.api("block?x={}&y={}&z={}".format(*TREE))["server"]["block"] == "game:log-grown-pine-ud"


def record(s):
    """The simulation's current record of this world."""
    pointers = list((s.society / "residents").glob("*/latest.json"))
    assert len(pointers) == 1, pointers
    return pointers[0].read_bytes()


def receipts(s):
    log = s.out / "data/Logs/server-main.log"
    return RECEIPT.findall(log.read_text("utf-8-sig", errors="replace")) if log.is_file() else []


def hire(s, site="build", code=PERSON, duty="arborist", agreed="Forestry", hour=12, keep=None):
    # Some sleep until half past eleven, and the first go to bed at half past seven.
    s.command(f"time set {hour}", "")
    s.command("time calendarspeedmul 0.1", "")
    s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), STAND)
    s.command("testsite " + site, "Site ready.")
    who = arrive(s, code)
    s.command("villagepact found Trial", "Founded Trial.")  # The command exists once there is a villager.
    s.command("villagepact newcomer off", "Nobody new comes to Trial.")  # Everybody here is part of the trial.
    if keep is not None:  # What the village wants before anybody can begin by themselves.
        s.command(f"villagepact keep {keep}", "The village keeps")
    return join(s, who, duty, agreed, BED)


def arrive(s, code, x=512066.5, z=512019.5, y=3):
    """Someone new comes to the village. Returns who it is."""
    before = {e["id"] for e in s.api("entities?code=" + code)["server"]}
    s.api("entity/spawn", dict(code=code, x=x, y=y + .1, z=z))
    time.sleep(1.5)
    person, = {e["id"] for e in s.api("entities?code=" + code)["server"]} - before
    return code, person


def join(s, who, duty, agreed, bed, stand=STAND, talk=None):
    """They take this bed and agree to work. Talk is where to ask them, if they are not near the bed."""
    person = who[1]
    s.choose(bed, stand, "villagepact bed", "Selected bed")
    if talk:
        s.api("teleport", dict(zip("xyz", talk)))
        time.sleep(1.5)

    def asked():
        """Whoever is in the middle of something cannot listen for a moment. A player asks again then."""
        replies = s.api("command", {"text": f"/villagepact offer {person} {duty}", "wait_ms": 750})["replies"]
        text = " ".join(r["text"] for r in replies)
        assert not text or "Considering" in text or "Resident unavailable" in text, text
        return re.search(r"[0-9a-f]{32}", text) if "Considering" in text else None
    ticket = wait(asked, 30, "them to listen")[0]

    def answered():
        replies = s.api("command", {"text": "/villagepact review " + ticket, "wait_ms": 750})["replies"]
        text = " ".join(r["text"] for r in replies)
        # A busy computer may not have an answer yet. The next question gets it.
        assert not text or "Decision pending" in text or agreed + " in exchange for lodging." in text, text
        return agreed in text
    wait(answered, 30, "an answer to the offer")
    members = lambda: s.command("villagepact roster", "population").count(duty.split()[0])
    before = members()
    s.command("villagepact confirm " + ticket, "")
    wait(lambda: members() > before, 30, "the new villager to join")
    return who


def order(s):
    """Asks for the timber. Returns the number of the order before this one."""
    person, before = ivo(s)
    earlier = before.get("arboristOrder", "")
    s.choose(TOOLS, STAND, "villagepact supply", "Selected supply")
    s.choose(STORE, STAND, "villagepact store", "Selected store")
    s.choose(TREE, STAND, f"villagepact timber {person} {earlier}".strip(), "Timber harvest ordered.")
    return earlier


def fell(s, done):
    """One order, which must be order number done. Returns its receipts from the simulation."""
    assert standing(s) and logs(s) == 4 * (done - 1), (standing(s), logs(s))
    start = len(receipts(s))
    earlier = order(s)
    seen = []

    def finished():
        now = ivo(s)[1]
        step = [now.get(k) for k in ("activity", "job", "result")]
        if not seen or seen[-1] != step:
            seen.append(step)
            print("  Ivo:", step, flush=True)
        assert step[1] != "blocked", (step, now.get("arboristProblem"))
        return step[1:] == ["done", "deposit completed"] and not now.get("unsettled")
    wait(finished, 150, "Ivo to bring in the timber")
    after, new = ivo(s)[1], receipts(s)[start:]
    assert after["orders"] == str(done) and after["arboristOrder"] != earlier, after
    assert not standing(s) and logs(s) == 4 * done, (standing(s), logs(s))
    assert [verb for _, verb, _ in new] == STEPS and all(result == "completed" for *_, result in new), new
    s.healthy()
    return new


def back(s, done, order):
    """Ivo as this save left them, still hired."""
    s.command("time calendarspeedmul 0.1", "")
    now = ivo(s)[1]
    assert now["orders"] == str(done) and now["arboristOrder"] == order and logs(s) == 4 * done, now
    assert "arborist" in s.command("villagepact roster", "Trial")
    s.aim((TREE[0] + .5, TREE[1] + 1, TREE[2] + .5), STAND)  # Nobody may stand where the new tree goes.


def main(simulation):
    report, records = {}, {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s)
        records["hired"] = record(s)
        report["first order"] = fell(s, 1)
        order = ivo(s)[1]["arboristOrder"]
        picture(s, PERSON, "first-order")
        s.stop()
        older, records["first save"] = s.out / "older.vcdbs", record(s)
        assert records["first save"] != records["hired"], "The order left no trace in the simulation record"
        shutil.copy2(s.save, older)
        print("PASS hired, felled a tree and saved", flush=True)

        s.play()
        assert record(s) == records["first save"], "Reopening changed the simulation record"
        back(s, 1, order)
        s.command("testsite plant", "Site ready.")
        report["second order"] = fell(s, 2)
        s.stop()
        records["second save"] = record(s)
        assert records["second save"] != records["first save"]
        print("PASS reopened, remembered the first order and finished a second", flush=True)

        shutil.copy2(older, s.save)
        s.play()
        assert record(s) == records["first save"], "The simulation did not go back with the older save"
        back(s, 1, order)
        s.command("testsite plant", "Site ready.")
        report["again from the older save"] = fell(s, 2)
        picture(s, PERSON, "older-save")
        s.stop()
        assert record(s) not in (records["first save"], records["second save"])
        print("PASS went back with the older save and carried on from there", flush=True)
    digests = {name: json.loads(data)["Digest"] for name, data in records.items()}
    (s.out / "report.json").write_text(
        json.dumps(dict(editor=s.facts, world=s.world, records=digests, receipts=report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

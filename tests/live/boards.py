"""Live trial: found a village, hire a carpenter, saw a log, save, reopen, and go back to an older save.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/boards.py run/local-01/engine
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait

CHEST, BED = (512064, 4, 512016), (512068, 4, 512020)
STAND = (512066.5, 4, 512017.5)
PERSON = "villagersample:resident-nico"
TOOLS = ["game:saw-copper", "game:chisel-copper", "game:hammer-copper"]


def nico(s):
    found = s.api("entities?code=" + PERSON)
    assert len(found["server"]) == len(found["client"]) == 1, found
    assert found["server"][0]["alive"], "Nico is not alive"
    return found["server"][0]["id"], found["server"][0]["watched"]


def chest(s):
    view = s.api("block?x={}&y={}&z={}".format(*CHEST))
    return {slot["index"]: (slot["code"], slot["count"]) for slot in view["server"]["inventory"]["slots"] if slot["count"]}


def record(s):
    """The simulation's current record of this world."""
    pointers = list((s.society / "residents").glob("*/latest.json"))
    assert len(pointers) == 1, pointers
    return pointers[0].read_bytes()


def look(s, block):
    s.aim((block[0] + .5, block[1] + .4, block[2] + .5), STAND)


def hire(s):
    s.command("testsite build", "Site ready.")
    s.aim((CHEST[0] + .5, 4.4, CHEST[2] + .5), STAND)
    s.api("entity/spawn", dict(code=PERSON, x=512066.5, y=4.1, z=512014.5))
    person = wait(lambda: nico(s)[0], 15, "Nico to appear") if not time.sleep(1) else None
    s.command("villagepact found Trial", "Founded Trial.")
    look(s, BED)
    s.command("villagepact bed", "Selected bed")
    answer = s.command(f"villagepact offer {person} carpentry", "Considering")
    ticket = re.search(r"[0-9a-f]{32}", answer)[0]

    def accepted():
        replies = s.api("command", {"text": "/villagepact review " + ticket, "wait_ms": 750})["replies"]
        text = " ".join(r["text"] for r in replies)
        assert "Decision pending" in text or "Carpentry in exchange for lodging." in text, text
        return "Carpentry" in text
    wait(accepted, 30, "Nico to answer")
    s.command("villagepact confirm " + ticket, "")
    wait(lambda: "carpentry" in s.command("villagepact roster", "Trial"), 30, "Nico to join")


def saw(s, done):
    """One order. Nico must finish it, and it must be order number done."""
    assert chest(s) == {**{i: (code, 1) for i, code in enumerate(TOOLS)}, 3: ("game:log-placed-oak-ud", 1)}, chest(s)
    person, _ = nico(s)
    look(s, CHEST)
    s.command("villagepact supply", "Selected supply")
    s.command(f"villagepact boards {person}", "Oak boards requested.")
    steps = []

    def finished():
        _, now = nico(s)
        step = [now.get("village:" + k) for k in ("activity", "job", "result")]
        if not steps or steps[-1] != step:
            steps.append(step)
            print("  Nico:", step, flush=True)
        assert step[1] != "blocked", step
        return step[1] == "done" and str(now.get("village:orders")) == str(done) and not now.get("village:unsettled")
    wait(finished, 90, "Nico to saw the log")
    assert chest(s) == {**{i: (code, 1) for i, code in enumerate(TOOLS)}, 4: ("game:plank-oak", 12)}, chest(s)
    s.healthy()
    return steps


def remembers(s, done):
    _, now = nico(s)
    assert str(now.get("village:orders")) == str(done), now
    assert "carpentry" in s.command("villagepact roster", "Trial")


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"], "Live carpentry trial on the stable editor") as s:
        hire(s)
        report["first"] = saw(s, 1)
        s.photo("first-order")
        s.stop()
        older, first = s.out / "older.vcdbs", record(s)
        shutil.copy2(s.save, older)
        print("PASS hired, sawed one log and saved", flush=True)

        s.play()
        remembers(s, 1)
        s.command("testsite restock", "Site ready.")
        report["second"] = saw(s, 2)
        s.stop()
        assert record(s) != first
        print("PASS reopened and sawed a second log", flush=True)

        shutil.copy2(older, s.save)
        s.play()
        assert record(s) == first, "The simulation did not go back with the older save"
        remembers(s, 1)
        s.command("testsite restock", "Site ready.")
        report["again"] = saw(s, 2)
        s.photo("older-save")
        s.stop()
        assert record(s) != first
        print("PASS went back to the older save and carried on from there", flush=True)
    s.untouched()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, steps=report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

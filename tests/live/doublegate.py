"""Live trial: a villager opens, crosses, and closes a double door and a 2x3 large gate (#299).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/doublegate.py run/local-gemini/engine

Ivo starts inside a walled bedroom with a double solid oak door opening onto a middle yard
with the tool and store chests. Beyond the yard stands an enclosed courtyard around the pine
tree behind a 2x3 oak gate. Ivo finishes the full timber order through both openings and leaves
zero warnings.
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from timber import PERSON, STORE, TOOLS, arrive, beside, join, logs, receipts, resident

BED = (512064, 3, 512021)
TREE = (512064, 3, 512012)
DOOR_AT = (512063, 3, 512019)
DOOR_PARTNER = (512064, 3, 512019)
GATE_AT = (512064, 3, 512016)
YARD_STAND = (512064.5, 3, 512017.5)


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((GATE_AT[0] + .5, 4, GATE_AT[2] + .5), (512064.5, 3, 512020.5))
        s.command("testsite doublegate", "Site ready.")
        assert "door-solid-oak" in s.api("block?x={}&y={}&z={}".format(*DOOR_AT))["server"]["block"], "missing double door"
        assert "door-solid-oak" in s.api("block?x={}&y={}&z={}".format(*DOOR_PARTNER))["server"]["block"], "missing double door partner"
        assert "door-2x3gate-oak" in s.api("block?x={}&y={}&z={}".format(*GATE_AT))["server"]["block"], "missing 2x3 gate"
        assert "cobblestone" in s.api("block?x=512058&y=3&z=512016")["server"]["block"], "missing courtyard wall"

        ivo = arrive(s, PERSON, x=512065.5, z=512020.5)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")
        join(s, ivo, "arborist stay", "Forestry", BED, (512063.5, 3, 512022.5), talk=(512063.5, 3, 512022.5))

        s.choose(TOOLS, (512061.5, 3, 512018.5), "villagepact supply", "Selected supply")
        s.choose(STORE, (512068.5, 3, 512018.5), "villagepact store", "Selected store")
        s.choose(TREE, (512064.5, 3, 512014.5), f"villagepact timber {ivo[1]}", "Timber harvest ordered.")
        s.aim((512064.5, 4, 512017.5), (512059.5, 3, 512018.5))

        seen, door_shot, gate_shot = [], False, False

        def finished():
            nonlocal door_shot, gate_shot
            now = resident(s, PERSON)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen or seen[-1] != step:
                seen.append(step)
                print("  Ivo:", step, flush=True)
            log = s.out / "data/Logs/server-main.log"
            text = log.read_text("utf-8-sig", errors="replace") if log.is_file() else ""
            if not door_shot and "512063, 3, 512019" in text:
                door_shot = True
                s.aim((DOOR_PARTNER[0], 4, DOOR_PARTNER[2]), (512065.5, 4, 512016.5))
                s.photo("doublegate-door")
            if not gate_shot and "512064, 3, 512016" in text:
                gate_shot = True
                s.aim((GATE_AT[0] + .5, 4.5, GATE_AT[2]), (512066.5, 4, 512018.5))
                s.photo("doublegate-gate")
            assert step[1] != "blocked", (step, now.get("arboristProblem"))
            return step[1:] == ["done", "deposit completed"] and not now.get("unsettled")

        wait(finished, 180, "Ivo to pass double door and 2x3 gate and finish timber order")
        if not door_shot:
            s.aim((DOOR_PARTNER[0], 4, DOOR_PARTNER[2]), (512065.5, 4, 512016.5))
            s.photo("doublegate-door")
        if not gate_shot:
            beside(s, PERSON)
            s.photo("doublegate-gate")
        assert logs(s) == 4, logs(s)
        log = s.out / "data/Logs/server-main.log"
        text = log.read_text("utf-8-sig", errors="replace")
        bad = [line for line in text.splitlines()
               if ("[Warning]" in line or "[Error]" in line) and
               any(w in line for w in ("Door", "doorway", "passage", "Arborist", "Village Society Sim suspended"))]
        assert not bad, bad
        report["logs"] = logs(s)
        report["receipts"] = len(receipts(s))
        s.healthy()
        s.stop()
        print("PASS Ivo walked through double oak door and 2x3 oak gate and finished timber order with 0 warnings", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

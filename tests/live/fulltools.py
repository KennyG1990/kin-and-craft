"""Live trial: the wood cutter keeps the axe and waits when the tool chest is full (#586).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/fulltools.py run/local-gemini/engine

When all slots of the tool chest are filled while Ivo fells a tree, Ivo returns with the axe, stays
at the order without any server warning, and finishes storing the axe and logs as soon as one
non-original slot opens.
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import PERSON, STORE, TOOLS, beside, hire, ivo, logs, order

WARNINGS = (
    "Tool slot unavailable",
    "Arborist work stopped",
    "Village Society Sim suspended",
)


def tools_slots(s):
    return s.api("block?x={}&y={}&z={}".format(*TOOLS))["server"]["inventory"]["slots"]


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s)
        earlier = order(s)
        wait(lambda: all("axe-felling" not in (slot.get("code") or "") for slot in tools_slots(s)),
             60, "Ivo to take the copper felling axe")
        s.command("testsite filltools", "Site ready.")
        assert all(slot["count"] > 0 for slot in tools_slots(s)), tools_slots(s)
        print("PASS filled all 16 slots of the tool chest while Ivo had the axe", flush=True)

        def waiting():
            now = ivo(s)[1]
            assert now.get("result") != "order returned", now
            act = now.get("activity") or ""
            return "is full" in act and "felling axe" in act

        wait(waiting, 120, "Ivo to wait with the felling axe at the full tool chest")
        log = s.out / "data/Logs/server-main.log"
        bad = [line for line in log.read_text("utf-8-sig", errors="replace").splitlines()
               if "[Warning]" in line and any(w in line for w in WARNINGS)]
        assert not bad, bad
        report["waiting"] = ivo(s)[1].get("activity")

        time.sleep(8)
        now = ivo(s)[1]
        assert now.get("result") != "order returned" and now.get("arboristOrder") != earlier, now
        bad = [line for line in log.read_text("utf-8-sig", errors="replace").splitlines()
               if "[Warning]" in line and any(w in line for w in WARNINGS)]
        assert not bad, bad
        beside(s, PERSON)
        s.photo("fulltools-waiting")
        print("PASS Ivo kept the axe and waited cleanly with zero warnings:", report["waiting"], flush=True)

        s.command("testsite freetool", "Site ready.")
        wait(lambda: ivo(s)[1].get("job") == "done" and ivo(s)[1].get("result") == "deposit completed" and
             not ivo(s)[1].get("unsettled"), 120, "Ivo to stow the axe and deposit timber")
        assert logs(s) == 4, logs(s)
        slots = tools_slots(s)
        assert slots[0]["code"] == "game:stone-granite" and "axe-felling" in (slots[5].get("code") or ""), slots
        bad = [line for line in log.read_text("utf-8-sig", errors="replace").splitlines()
               if "[Warning]" in line and any(w in line for w in WARNINGS)]
        assert not bad, bad
        beside(s, PERSON)
        s.photo("fulltools-done")
        s.healthy()
        s.stop()
        report["slots_0_5"] = [slots[0]["code"], slots[5]["code"]]
        print("PASS Ivo returned the axe to freed slot 5 and finished storing all 4 logs", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

"""Live trial: cook uses a shared firestarter even after someone wears and moves it (#442).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/sharedfire.py run/local-gemini/engine

While Pia walks toward the supply chest to gather ingredients for a spelt porridge order, the
trial wears the firestarter by 2 uses and moves it to slot 12. Pia must pick it up without
stopping or warning, cook the meal, and finish cleanly. Then the trial takes the firestarter out
before a second order, waits for Pia's plain waiting notice (with zero warnings), puts a worn
firestarter into slot 14, and verifies Pia resumes and finishes the second meal.
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import beside, hire, resident
from trades import SHELF, SUPPLY, chest

PIA = "kinandcraft:resident-pia"


def porridge(s):
    return sum(count for name, count in chest(s, SHELF).values() if name == "bowl-blue-meal")


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "cook", PIA, "cook stay", "Cooking", 10)
        wait(lambda: "(cooking)" in s.command("villagepact workplace", "").lower(), 20, "Pia to settle kitchen")
        person, _ = resident(s, PIA)
        s.command("time calendarspeedmul 1", "")
        beside(s, PIA)
        s.command(f"villagepact cook {person}", "Cooking ordered.")

        wait(lambda: "supply chest" in (resident(s, PIA)[1].get("activity") or "").lower(), 30,
             "Pia to walk to supply chest")
        s.command("testsite wearfire", "Site ready.")
        assert 12 in chest(s, SUPPLY) and chest(s, SUPPLY)[12][0] == "firestarter", chest(s, SUPPLY)

        wait(lambda: resident(s, PIA)[1].get("job") == "done" and
             resident(s, PIA)[1].get("result") == "deposit completed" and
             not resident(s, PIA)[1].get("unsettled"), 180, "Pia to finish first meal with worn moved firestarter")
        assert porridge(s) == 1, chest(s, SHELF)
        beside(s, PIA)
        s.photo("sharedfire-done")
        print("PASS Pia cooked first porridge with worn firestarter moved to slot 12", flush=True)

        # Second order: someone takes the firestarter before gather, then puts a worn one back in slot 14.
        earlier = resident(s, PIA)[1]["cookOrder"]
        s.command("testsite dousefire", "Site ready.")
        s.command("testsite restockcook", "Site ready.")
        s.command("testsite putfire", "Site ready.")
        beside(s, PIA)
        s.command(f"villagepact cook {person} {earlier}", "Cooking ordered.")
        wait(lambda: "supply chest" in (resident(s, PIA)[1].get("activity") or "").lower(), 30,
             "Pia to walk to supply chest for second meal")
        s.command("testsite takefire", "Site ready.")
        wait(lambda: "took the firestarter" in (resident(s, PIA)[1].get("activity") or "").lower(),
             60, "Pia to report somebody else took the firestarter")
        report["waited"] = resident(s, PIA)[1].get("activity")

        time.sleep(3)
        s.command("testsite putfire", "Site ready.")
        wait(lambda: resident(s, PIA)[1].get("job") == "done" and
             resident(s, PIA)[1].get("result") == "deposit completed" and
             not resident(s, PIA)[1].get("unsettled"), 180, "Pia to finish second meal after firestarter returned")
        assert porridge(s) == 2, chest(s, SHELF)

        log = s.out / "data/Logs/server-main.log"
        bad = [line for line in log.read_text("utf-8-sig", errors="replace").splitlines()
               if "[Warning]" in line and
               any(w in line for w in ("Cook work stopped", "Firestarter changed", "Village Society Sim suspended"))]
        assert not bad, bad
        report["porridge"] = porridge(s)
        s.healthy()
        s.stop()
        print("PASS Pia waited with zero warnings and finished second porridge after worn firestarter returned", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

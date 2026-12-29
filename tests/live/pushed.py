"""Live trial (#222): cook, baker and glassmaker recover from being pushed off their standing block without 'Trying again soon'.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/pushed.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from timber import beside, hire, resident

JOBS = [
    ("cook", "kinandcraft:resident-pia", "cook", "Cooking", "cook", "Cooking ordered.", 10, "pushed-cook"),
    ("baker", "kinandcraft:resident-otto", "baker", "Baking", "baker", "Baking ordered.", 10, None),
    ("glass", "kinandcraft:resident-enno", "glass day", "Glassmaking", "glass", "Glassmaking ordered.", 8, "pushed-done"),
]


def run_one(simulation, site, code, duty, agreed, cmd, reply, hour, photo_name):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, site, code, duty, agreed, hour=hour)
        s.command("testsite dry", "Site ready.")
        roster = lambda: s.command("villagepact workplace", "")
        wait(lambda: f"({agreed.lower()})" in roster().lower(), 20, f"the {cmd} to get a workplace")
        s.command("time calendarspeedmul 1", "")
        s.command(f"villagepact {cmd} {who[1]}", reply)
        seen = []
        shoved = False
        fast = False

        def done():
            nonlocal shoved, fast
            now = resident(s, who)[1]
            act = now.get("activity") or ""
            job = now.get("job") or ""
            res = now.get("result") or ""
            prob = now.get(f"{cmd}Problem") or ""
            step = (act, job, res)
            if not seen or seen[-1] != step:
                seen.append(step)
                print(f"  {cmd}:", step, flush=True)
            if cmd == "glass":
                burning = "h left" in act or act == "Sleeping"
                if burning != fast:
                    fast = burning
                    s.command(f"time calendarspeedmul {8 if fast else 1}", "")
            assert "Trying again soon" not in act, f"{cmd} showed Trying again soon: {step}"
            assert "Check standing position" not in prob, f"{cmd} hit Check standing position: {prob}"
            assert "I cannot stand still" not in prob, f"{cmd} hit I cannot stand still: {prob}"
            assert job != "blocked", f"{cmd} became blocked: {step} problem={prob}"
            if not shoved and any(k in act for k in ("Preparing", "Loading", "Lighting", "Preheating", "Making", "Smelting", "Baking", "Cooking")):
                s.command("testsite shove", "Shoved")
                shoved = True
                print(f"  {cmd}: shoved off standing block during {act!r}", flush=True)
            return job == "done"

        wait(done, 480 if cmd == "glass" else 300, f"{cmd} to complete order after shove")
        assert shoved, f"{cmd} never reached a working step to shove during"
        log = s.out / "data/Logs/server-main.log"
        if log.is_file():
            text = log.read_text("utf-8-sig", errors="replace")
            assert "Check standing position" not in text, f"{cmd} logged Check standing position"
            assert "I cannot stand still" not in text, f"{cmd} logged I cannot stand still"
        if photo_name:
            beside(s, who)
            s.photo(photo_name)
        print(f"PASS {cmd} recovered cleanly from mid-step shove with zero 'Trying again soon' warnings", flush=True)
        s.healthy()
        s.stop()
    return dict(trade=cmd, shoved=shoved, states=len(seen))


def main(simulation):
    results = [run_one(simulation, *job) for job in JOBS]
    print("PASS all three trades (cook, baker, glass) recovered without 'Trying again soon'", flush=True)
    print("Summary:", json.dumps(results), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

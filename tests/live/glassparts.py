"""Live trial: glassmaker rebuilds a spent bloomery reusing finished parts left in supply (#674).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/glassparts.py run/local-gemini/engine

Enno smelts a first batch of plain glass cleanly, leaving a spent bloomery site. Then the
supply chest receives a finished bloomerybase-north plus only 4 firebricks (instead of 12),
alongside fresh quartz and charcoal. Enno must accept the rebuild order, use the saved base,
craft only the chimney from the 4 bricks, rebuild, and deliver a second batch of glass.
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from timber import beside, entity, hire, resident
from trades import SHELF, chest

ENNO = "kinandcraft:resident-enno"


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        enno = hire(s, "glass", ENNO, "glass stay", "Glassmaking", 10)
        wait(lambda: "(glassmaking)" in s.command("villagepact workplace", "").lower(), 20, "Enno to settle glassworks")
        person = enno[1]

        def run_order(ticket_arg=""):
            at = entity(s, enno)
            stand = (at["x"] - 2, at["y"], at["z"] + 3)
            if abs(stand[0] - 512074.5) < 2 and abs(stand[2] - 512014.5) < 2:
                stand = (at["x"] + 2, at["y"], at["z"] - 3)
            s.aim((at["x"], at["y"] + 1, at["z"]), stand)
            cmd = f"villagepact glass {person}" + (f" {ticket_arg}" if ticket_arg else "")
            s.command(cmd, "Glassmaking ordered.")
            fast = False

            def done():
                nonlocal fast
                now = resident(s, enno)[1]
                act = now.get("activity") or ""
                burning = "h left" in act or act == "Sleeping"
                if burning != fast:
                    fast = burning
                    s.command(f"time calendarspeedmul {8 if fast else 1}", "")
                assert now.get("job") != "blocked", (now.get("activity"), now.get("glassProblem"))
                return now.get("job") == "done" and now.get("result") == "deposit completed" and not now.get("unsettled")

            wait(done, 1200, "Enno to finish glassmaking order")
            s.command("time calendarspeedmul 1", "")
            return resident(s, enno)[1]["glassOrder"]

        first_ticket = run_order()
        glass_after_1 = sum(count for name, count in chest(s, SHELF).values() if name == "glass-plain")
        assert glass_after_1 == 2, chest(s, SHELF)
        print("PASS first glass order finished; 2 plain glass stored", flush=True)

        s.command("testsite glassbase", "Site ready.")
        second_ticket = run_order(first_ticket)
        glass_after_2 = sum(count for name, count in chest(s, SHELF).values() if name == "glass-plain")
        assert glass_after_2 == 4, chest(s, SHELF)
        s.aim((512074.5, 3.8, 512014.5), (512074.5, 3, 512018.5))
        s.photo("glassparts-rebuilt")
        report["glass_total"] = glass_after_2
        report["tickets"] = [first_ticket, second_ticket]
        s.healthy()
        s.stop()
        print("PASS second glass order rebuilt bloomery using saved base + 4 bricks -> 4 plain glass total", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

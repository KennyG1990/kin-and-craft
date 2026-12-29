"""Live trial (#551): three villagers share a chest inside a 1-block-deep hollow with one stepped doorway exit for >= 1 game hour with zero Society Sim warnings.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/hollowchest.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import block
from timber import arrive, join, resident

HOLLOW_STORE = (512070, 2, 512017)
COOK_STORE = (512061, 3, 512018)
TOOLS = (512061, 3, 512017)
FIRE = (512063, 3, 512017)
OVEN = (512062, 3, 512015)
BEDS = ((512060, 3, 512021), (512062, 3, 512021), (512064, 3, 512021))


def chest_counts(s, pos):
    slots = block(s, *pos)["inventory"]["slots"]
    return {sl["code"].removeprefix("game:"): sl["count"] for sl in slots if sl["count"]}


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 10", "")
        s.command("time calendarspeedmul 1.5", "")
        s.aim((512067.5, 2.5, 512017.5), (512064.5, 3, 512017.5))
        s.command("testsite hollow", "Site ready.")

        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")

        ivo = arrive(s, "kinandcraft:resident-ivo", x=512065.5, z=512019.5)
        pia = arrive(s, "kinandcraft:resident-pia", x=512063.5, z=512019.5)
        otto = arrive(s, "kinandcraft:resident-otto", x=512061.5, z=512019.5)

        def assign_bed(who, bed, duty, agreed):
            return join(s, who, duty, agreed, bed, stand=(bed[0] + .5, 3, bed[2] + 2.5))

        assign_bed(ivo, BEDS[0], "arborist stay", "Forestry")
        assign_bed(pia, BEDS[1], "cook stay", "Cooking")
        assign_bed(otto, BEDS[2], "baker stay", "Baking")

        # Configure all three workplaces to share the single chest inside the sunken hollow while no orders run.
        s.choose(TOOLS, (512061.5, 3, 512015.5), "villagepact supply", "Selected supply")
        s.choose(HOLLOW_STORE, (512069.5, 2, 512017.5), "villagepact store", "Selected store")
        s.choose(TOOLS, (512061.5, 3, 512015.5), f"villagepact workplace {ivo[1]}", ".")

        s.choose(HOLLOW_STORE, (512069.5, 2, 512017.5), "villagepact supply", "Selected supply")
        s.choose(COOK_STORE, (512061.5, 3, 512019.5), "villagepact store", "Selected store")
        s.choose(FIRE, (512063.5, 3, 512019.5), f"villagepact workplace {pia[1]}", ".")

        s.choose(HOLLOW_STORE, (512069.5, 2, 512017.5), "villagepact supply", "Selected supply")
        s.choose(COOK_STORE, (512061.5, 3, 512019.5), "villagepact store", "Selected store")
        s.choose(OVEN, (512062.5, 3, 512017.5), f"villagepact workplace {otto[1]}", ".")

        workplaces = s.command("villagepact workplace", "70, 2, 17")
        assert workplaces.count("70, 2, 17") == 3, workplaces

        # Stuff hollow store near full (3 empty slots = arborist Free minimum), then enable autonomous OwnWork across all three trades.
        s.command("testsite hollowfill", "Site ready.")
        s.command("villagepact keep 1", "The village keeps")

        # Wait >= 48 real seconds at calendarspeedmul=1.5 (> 1.2 in-game hours) observing autonomous traffic through the doorway.
        began = time.monotonic()
        completed, active = set(), set()
        while time.monotonic() - began < 48:
            time.sleep(2.0)
            for label, who in (("ivo", ivo), ("pia", pia), ("otto", otto)):
                info = resident(s, who)[1]
                if info.get("job"):
                    active.add(label)
                if info.get("result", "").endswith("completed"):
                    completed.add(label)

        def produced():
            for label, who in (("ivo", ivo), ("pia", pia), ("otto", otto)):
                info = resident(s, who)[1]
                if info.get("result", "").endswith("completed"):
                    completed.add(label)
            hc = chest_counts(s, HOLLOW_STORE)
            cc = chest_counts(s, COOK_STORE)
            return completed >= {"ivo", "pia", "otto"} and any(k.startswith("log-") for k in hc) and bool(cc)

        wait(produced, 270, "all three villagers working in and out of hollow")
        hollow_end = chest_counts(s, HOLLOW_STORE)
        cook_end = chest_counts(s, COOK_STORE)
        print(f"  Observed active={sorted(active)} completed={sorted(completed)} hollow={hollow_end} cook={cook_end}", flush=True)
        s.aim((512068.5, 2.5, 512017.5), (512062.0, 5.5, 512022.5))
        s.photo("hollowchest-done")

        log = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad = [line for line in log.splitlines()
               if "Village Society Sim suspended" in line or "No route to the work area" in line]
        assert not bad, f"Unexpected route/suspension warning inside hollow: {bad}"
        print("PASS three villagers worked in and out of stepped hollow chest for > 1 game hour with zero warnings", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, elapsedRealSeconds=round(time.monotonic() - began, 1), completed=sorted(completed), active=sorted(active)), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

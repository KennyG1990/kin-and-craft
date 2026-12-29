"""Live trial (#581): greenhouse planning requires glassmaker + real glass, builds from real glass panes, and registers as an enclosed sunlit room.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/glasshouse.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import YARD
from timber import arrive, entity, hire, join, resident

THEA = "kinandcraft:resident-thea"
ENNO = "kinandcraft:resident-enno"
BED2 = (512062, 3, 512021)


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        thea = hire(s, "glasshouse_setup", THEA, "builder stay", "Building", hour=10, keep=0)

        # Arm 1a: no glassmaker, zero glass -> must refuse greenhouse.
        s.command("villagepact home greenhouse", "A greenhouse needs a glassmaker and real glass first.", refused=True)
        chk = json.loads(s.command("testsite glasshouse_check", "found"))
        assert chk["found"] is False, chk
        print("PASS Arm 1a: refused greenhouse with zero glass and no glassmaker", flush=True)

        # Arm 1b: real glass present, still no glassmaker -> must still refuse.
        s.command("testsite glasshouse_stock_glass", "Stocked glass.")
        s.command("villagepact home greenhouse", "A greenhouse needs a glassmaker and real glass first.", refused=True)
        chk = json.loads(s.command("testsite glasshouse_check", "found"))
        assert chk["found"] is False, chk
        print("PASS Arm 1b: refused greenhouse with glass in chest but no glassmaker", flush=True)

        # Arm 1c: clear glass and hire glassmaker (still zero glass & no bloomery) -> must still refuse.
        s.command("testsite glasshouse_clear_glass", "Cleared glass.")
        enno_raw = arrive(s, ENNO, x=512063.5, z=512023.5)
        join(s, enno_raw, "glass stay", "Glassmaking", BED2)
        s.command("villagepact home greenhouse", "A greenhouse needs a glassmaker and real glass first.", refused=True)
        chk = json.loads(s.command("testsite glasshouse_check", "found"))
        assert chk["found"] is False, chk
        print("PASS Arm 1c: refused greenhouse with glassmaker hired but zero real glass", flush=True)

        # Arm 2: stock real glass-plain -> home greenhouse plans & builder constructs greenhouse with real panes.
        s.command("testsite glasshouse_stock_glass", "Stocked glass.")
        s.command("villagepact home greenhouse", "is thinking about a greenhouse.")

        def plan_ready():
            st = json.loads(s.command("testsite glasshouse_check", "found"))
            return st if st["found"] else None

        planned = wait(plan_ready, 60, "greenhouse plan to be chosen")
        print("  Greenhouse planned:", planned, flush=True)

        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        ax, ay, az = planned["planAt"]
        s.aim((ax + 3.5, ay + 2.0, az + 3.5), (YARD[0] - 8.5, 3.0, YARD[2] + 4.5))
        if resident(s, thea)[1].get("job") in (None, "", "done"):
            s.command(f"villagepact build {thea[1]}", "Building the greenhouse.")

        seen = []
        last_kick = time.monotonic()
        last_check = 0.0

        def built():
            nonlocal last_kick, last_check
            now = resident(s, thea)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen or seen[-1] != step:
                seen.append(step)
                print("  Thea:", step, flush=True)
            assert now.get("job") != "blocked", (step, now.get("builderProblem"))
            should_check = (
                now.get("job") == "done"
                or "Finished" in (now.get("activity") or "")
                or time.monotonic() - last_check >= 12.0
            )
            if should_check:
                last_check = time.monotonic()
                st = json.loads(s.command("testsite glasshouse_check", "found"))
                if st["done"]:
                    return st
            if now.get("job") == "done" and time.monotonic() - last_kick > 6:
                s.command("time set 10", "")
                s.api("command", {"text": f"/villagepact build {thea[1]}", "wait_ms": 500})
                last_kick = time.monotonic()
            time.sleep(1.5)
            return None

        final = wait(built, 420, "builder to complete greenhouse with real glass")
        print("  Final greenhouse check:", final, flush=True)
        assert final["found"] and final["done"], final
        assert final["paneTotal"] >= 70, final
        assert final["realGlassCount"] == final["paneTotal"], final
        assert final["nonGlassPaneCount"] == 0, final
        assert final["roomExitCount"] == 0 and final["roomSkylightCount"] > final["roomNonSkylightCount"] and final["isGreenhouse"], final

        ax, ay, az = final["planAt"]
        wide, deep = final["wide"], final["deep"]
        fx, fy, fz = final["front"]
        sx = fx + (6 if fx >= ax + wide // 2 else -6)
        sz = fz + (8 if fz >= az + deep // 2 else -8)
        s.aim((ax + wide * 0.5, ay + 2.0, az + deep * 0.5), (sx + 0.5, 3.0, sz + 0.5))
        s.photo("glasshouse-built")

        print(f"PASS greenhouse built with {final['realGlassCount']}/{final['paneTotal']} real glass panes (skylight={final['roomSkylightCount']}, nonSkylight={final['roomNonSkylightCount']})", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, greenhouse=final), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

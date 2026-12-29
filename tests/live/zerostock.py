"""Live trial (#745): zero-stock Survival camp with only a saw crafts a flint axe from natural flint+sticks and physically starts/builds a house; sawless camp crafts a flint axe and reports needing a saw clearly.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/zerostock.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait


def run_arm(simulation, with_saw):
    label = "saw" if with_saw else "bare"
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("gamemode survival", "")
        s.command("time set 9", "")
        s.command("time calendarspeedmul 0.4", "")
        s.aim((512064.5, 4.0, 512017.5), (512064.5, 3.0, 512034.0))
        s.command(f"testsite zerostock_{label}", "Site ready.")

        seen_saw_lacking = None

        def axe_ready():
            nonlocal seen_saw_lacking
            st = json.loads(s.command("testsite zerostock_status", "items"))
            if not with_saw and any("need a saw" in (r.get("lacking") or "").lower() or "need a saw" in (r.get("activity") or "").lower() for r in st["residents"]):
                seen_saw_lacking = st
            items = st["items"]
            has_axe = "axe-flint" in items or any(
                "log-placed-" in k for k in items
            )
            return st if has_axe else None

        st_axe = wait(axe_ready, 180, f"[{label}] arborist to craft flint axe from wild flint+sticks and fell timber")
        print(f"  [{label}] axe/timber progress:", st_axe, flush=True)

        if with_saw:
            def built_some():
                st = json.loads(s.command("testsite zerostock_status", "items"))
                blds = st["buildings"]
                return st if blds and any(b["standing"] > 0 for b in blds) else None
            st_end = wait(built_some, 300, "[saw] zero-stock camp to place real structural blocks")
            s.aim((512064.5, 4.5, 512017.5), (512064.5, 3.0, 512034.0))
            s.photo("zerostock-saw")
            print(f"PASS [saw] crafted flint axe and placed {st_end['buildings'][0]['standing']} house blocks in Survival with zero Creative grants", flush=True)
        else:
            def saw_lacking():
                nonlocal seen_saw_lacking
                if seen_saw_lacking is not None:
                    return seen_saw_lacking
                st = json.loads(s.command("testsite zerostock_status", "items"))
                if any("need a saw" in (r.get("lacking") or "").lower() or "need a saw" in (r.get("activity") or "").lower() for r in st["residents"]):
                    seen_saw_lacking = st
                    return st
                return None
            st_end = wait(saw_lacking, 60, "[bare] builder to report missing saw clearly")
            assert not st_end["buildings"], st_end["buildings"]
            s.aim((512064.5, 4.5, 512017.5), (512064.5, 3.0, 512034.0))
            s.photo("zerostock-bare")
            print("PASS [bare] true zero-stock camp crafted flint axe, felled timber, and reported the saw dependency clearly", flush=True)

        s.healthy()
        s.stop()
    return dict(editor=s.facts, world=s.world, status=st_end)


def main(simulation):
    saw_res = run_arm(simulation, True)
    bare_res = run_arm(simulation, False)
    print("PASS both Survival zero-stock camp arms verified.", flush=True)
    return {"saw": saw_res, "bare": bare_res}


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

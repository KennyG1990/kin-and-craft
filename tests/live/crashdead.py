"""Live trial (#271): villagers killed right before a crash rollback or while the mod is disabled stay dead, while lost living villagers (#260) still return.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/crashdead.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import arrive, join


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512062.5, 3.5, 512021.5), (512062.5, 3.0, 512023.5))
        s.command("testsite crashdead", "Site ready.")

        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")

        a = arrive(s, "kinandcraft:resident-ivo", x=512060.5, z=512019.5)
        b = arrive(s, "kinandcraft:resident-pia", x=512062.5, z=512019.5)
        c = arrive(s, "kinandcraft:resident-thea", x=512064.5, z=512019.5)

        join(s, a, "arborist stay", "Forestry", (512060, 3, 512021), stand=(512060.5, 3, 512023.5))
        join(s, b, "cook stay", "Cooking", (512062, 3, 512021), stand=(512062.5, 3, 512023.5))
        join(s, c, "builder stay", "Building", (512064, 3, 512021), stand=(512064.5, 3, 512023.5))

        armed = s.command("testsite crashdead_arm", "Armed ")
        print(" ", armed, flush=True)

        # Wait for Settled=5 LookForLost ticks so living control C returns, then verify dead A & B remain absent and purged.
        def settled():
            raw = s.command("testsite crashdead_status", "cAlive")
            st = json.loads(raw)
            return st if st["cAlive"] == 1 else None

        st = wait(settled, 45, "lost living control C to return via LookForLost")
        time.sleep(8.0)
        st = json.loads(s.command("testsite crashdead_status", "cAlive"))
        assert st["aAlive"] == 0 and st["aFallen"] and not st["aGrant"], st
        assert st["bAlive"] == 0 and st["bFallen"] and not st["bGrant"], st
        assert st["cAlive"] == 1 and not st["cFallen"] and st["cGrant"], st

        s.aim((512064.5, 3.5, 512021.5), (512062.5, 5.5, 512028.0))
        s.photo("crashdead-done")
        print(f"PASS dead stayed dead (crash={st['aAlive']}, modOff={st['bAlive']}) and lost living control returned (cAlive={st['cAlive']})", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, status=st), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

r"""Live trial for #711: Four-high rammed-earth drawgate build using temporary steps before fitting the winch.
- Loads the real rammed-draw-gate lower half (y=0..3) and wall-rammed-earth style.
- Pre-places only the masonry shell so exactly 13 pieces remain: 12 gate bars (y=3..6) and 1 winch (y=3).
- Runs the real production Rehearsal and asserts temporary footholds are planned and the winch comes after
  all 12 bars and after the last foothold.
- Has Thea autonomously build all 12 bars (including height-3 bars at y=6), clean up temporary steps, and
  fit the winch last, enforcing on every poll that no winch appears before all 12 bars stand.
- Raises the built 4-high drawgate to notch 16 (bars at y=7..10, entire 3x4 opening clear), lowers it back
  to y=3..6, and bars it shut.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch19_drawgate4.py run/sim-v61-rc2/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Session, wait
from timber import arrive, join

ARTIFACT_DIR = ROOT / "run/live/batch19_proof"
BUILDER_CODE = "kinandcraft:resident-thea"
SUPPLY = (512056, 3, 512023)
BED = (512066, 3, 512023)
STAND = (512064.5, 3, 512023.5)


def status(s):
    return json.loads(s.command("testsite batch19_status", "houseDone"))


def main(simulation):
    began = time.monotonic()
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")
        s.command("testsite batch19_setup", "Site ready.")

        s.api("teleport", dict(x=512061.5, y=5.5, z=512025.0))
        time.sleep(0.4)
        thea = arrive(s, BUILDER_CODE, 512064.5, 512023.5)
        s.command("villagepact found Gatevale", "Founded Gatevale.")
        s.command("villagepact newcomer off", "Nobody new comes to Gatevale.")
        join(s, thea, "builder stay", "Building", BED, stand=STAND)

        s.choose(SUPPLY, (512056.5, 3, 512024.5), "villagepact supply", "Selected supply")
        plan = json.loads(s.command("testsite batch19_plan", "missingCount"))
        print("Plan:", plan, flush=True)
        assert plan["missingCount"] == 13, plan
        assert plan["barsCount"] == 12, plan
        assert plan["winchCount"] == 1, plan
        assert plan["footholdsInOrder"] is True, plan
        assert plan["winchAfterBars"] is True, plan
        assert plan["winchAfterSteps"] is True, plan
        assert plan["barYs"] == [3, 4, 5, 6], plan

        s.aim((512061.5, 4.8, 512013.5), (512061.5, 5.2, 512022.0))
        # OwnWork automatically dispatches Thea once batch19_plan registers the gatehouse;
        # only issue an explicit build command if she has not already taken the order.
        if status(s)["builder"].get("job") != "builder":
            s.command(f"villagepact build {thea[1]}", "Building")

        saw_step = [False]
        saw_y6_bar = [False]
        last_act = [""]

        def poll_build():
            st = status(s)
            b = st["builder"]
            act = b.get("activity") or ""
            if act != last_act[0] or st["stepsCount"] > 0 or st["passageSteps"] > 0:
                last_act[0] = act
                print(
                    f"  [BUILD {time.monotonic()-began:4.0f}s] job={b.get('job')} bars={len(st['bars'])} "
                    f"winch={len(st['winches'])} miss={st['missingCount']} steps={st['stepsCount']} "
                    f"psteps={st['passageSteps']} act={act}",
                    flush=True,
                )
            assert b.get("job") != "blocked", f"Builder blocked: {st}"
            if st["stepsCount"] > 0 or st["passageSteps"] > 0:
                saw_step[0] = True
            if any(bar["y"] == 6 for bar in st["bars"]):
                saw_y6_bar[0] = True
            if len(st["winches"]) > 0:
                assert len(st["bars"]) == 12, f"Winch placed before all 12 bars! {st}"
            if (
                st["houseDone"] is True
                and st["missingCount"] == 0
                and len(st["bars"]) == 12
                and len(st["winches"]) == 1
                and st["stepsCount"] == 0
                and st["passageSteps"] == 0
                and b.get("job") == "done"
            ):
                return st
            time.sleep(0.5)
            return None

        built = wait(poll_build, 300, "Thea to build 4-high drawgate and winch")
        assert sorted({b["y"] for b in built["bars"]}) == [3, 4, 5, 6], built["bars"]
        print(f"PASS built 4-high drawgate (saw_step={saw_step[0]}, saw_y6_bar={saw_y6_bar[0]})", flush=True)

        s.aim((512061.5, 4.8, 512013.5), (512061.5, 5.2, 512022.0))
        time.sleep(0.3)
        s.photo("batch19-drawgate4-built")
        shutil.copy2(s.out / "batch19-drawgate4-built.png", ARTIFACT_DIR / "batch19-drawgate4-built.png")

        # Raise the 4-high drawgate all the way up (16 notches -> bars at y=7..10).
        s.command("testsite batch19_raise", "Site ready.")

        def poll_up():
            st = status(s)
            w = st["winches"][0]
            if w["up"] is True and w["raised"] == 16:
                return st
            time.sleep(0.5)
            return None

        up_st = wait(poll_up, 30, "4-high drawgate to raise to notch 16")
        assert len(up_st["bars"]) == 12, up_st["bars"]
        assert sorted({b["y"] for b in up_st["bars"]}) == [7, 8, 9, 10], up_st["bars"]
        print("PASS 4-high drawgate raised cleanly to notch 16 (y=7..10, opening clear)", flush=True)

        s.aim((512061.5, 4.8, 512013.5), (512061.5, 5.2, 512022.0))
        time.sleep(0.3)
        s.photo("batch19-drawgate4-raised")
        shutil.copy2(s.out / "batch19-drawgate4-raised.png", ARTIFACT_DIR / "batch19-drawgate4-raised.png")

        # Lower it back down to y=3..6 and bar it at dusk (prevents daytime gatekeeping from immediately re-opening it).
        s.command("time set 20", "")
        s.command("testsite batch19_lower", "Site ready.")

        def poll_down():
            st = status(s)
            w = st["winches"][0]
            if w["down"] is True and w["raised"] == 0:
                return st
            time.sleep(0.5)
            return None

        down_st = wait(poll_down, 20, "4-high drawgate to lower to notch 0")
        assert len(down_st["bars"]) == 12, down_st["bars"]
        assert sorted({b["y"] for b in down_st["bars"]}) == [3, 4, 5, 6], down_st["bars"]
        print("PASS 4-high drawgate lowered cleanly to notch 0 (y=3..6)", flush=True)

        # Bar the shut gate.
        s.command("testsite batch19_bar", "Site ready.")
        barred_st = status(s)
        assert barred_st["winches"][0]["barred"] is True, barred_st["winches"]
        print("PASS 4-high drawgate barred cleanly", flush=True)

        s.healthy()
        s.stop()
    print(f"PASS batch19_drawgate4 complete in {(time.monotonic()-began)/60:.2f} min", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

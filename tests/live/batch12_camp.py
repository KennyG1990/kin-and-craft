"""Live trial for Batch 12 Camp Planning, Wall Cadence, & Arborist Recovery:
- #695: plural grammar in Store empty error ("There are no oak logs left in the heap chest")
- #696: failed Aside errand returns via OrderRecovery without blocking arborist's own tree-felling trade for 5 min
- #692: treeless="yes" with 43 logs lifts target to 48 in camp so arborist resumes felling & clears treeless
- #690 + #686 + #693 + #694: cleared cooldown after failed craft search lets free-bed 6-member camp plan wall immediately,
  no concurrent stray house starts during lining/wallThinking, wall launches with nextWall=0, bedless buildings don't push nextHouse=Hour+1,
  and finishing piece 0 transitions to piece 1 within < 35s (not 1h / 120s)

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch12_camp.py run/local-gemini/engine [all|arborist|wall]
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait


def run_arborist(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")
        s.command("testsite batch12_arborist_setup", "Site ready.")

        def settled():
            info = s.command("testsite campworkplaces", "")
            return "(arborist)" in info and "512068,3,512017" in info

        wait(settled, 60, "camp arborist to settle workplace")

        def ready_for_errand():
            try:
                return json.loads(s.command("testsite batch12_arborist_errand", "ticket"))
            except AssertionError:
                time.sleep(1.0)
                return False

        errand_info = wait(ready_for_errand, 120, "arborist to become free for returned-errand check")
        errand_ticket = errand_info["ticket"]
        print("  Armed returned errand ticket:", errand_ticket, flush=True)

        saw_plural_msg = False
        saw_returned_aside = False

        def unblocked_chop():
            nonlocal saw_plural_msg, saw_returned_aside
            st = json.loads(s.command("testsite batch12_arborist_status", "logs"))
            if "There are no oak logs left" in (st.get("problem") or "") or "There are no oak logs left" in (st.get("activity") or ""):
                saw_plural_msg = True
            log_file = s.out / "data/Logs/server-main.log"
            if not saw_plural_msg and log_file.exists():
                if "waits: There are no oak logs left in the heap chest's store" in log_file.read_text("utf-8-sig", errors="replace"):
                    saw_plural_msg = True
            if st.get("returnedAside") == errand_ticket:
                saw_returned_aside = True
            if saw_plural_msg and saw_returned_aside and st["logs"] >= 4:
                return st
            time.sleep(1.0)
            return False

        arbor1 = wait(unblocked_chop, 120, "arborist to fail plural errand (#695), return via OrderRecovery (#696), and chop tree without 5m wait")
        print("  Arborist after #695/#696 recovery:", arbor1, flush=True)

        def arm43():
            try:
                s.command("testsite batch12_arborist_43", "Armed 43 logs")
                return True
            except AssertionError:
                time.sleep(0.25)
                return False

        wait(arm43, 60, "arborist to become free and accept 43-log #692 setup")
        s.command("time add 2", "")

        def treeless_cleared():
            st = json.loads(s.command("testsite batch12_arborist_status", "treeless"))
            if st["logs"] >= 48 and st["treeless"] == "":
                return st
            time.sleep(1.0)
            return False

        arbor2 = wait(treeless_cleared, 150, "arborist to lift target to 48 when treeless=yes in camp and clear treeless (#692)")
        print("  Arborist after #692 check:", arbor2, flush=True)

        s.command("gamemode spectator", "")
        s.aim((512065.0, 3.8, 512017.0), (512061.0, 6.2, 512023.0))
        s.photo("batch12-arborist")
        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad_lines = [line for line in log_text.splitlines() if "Village Society Sim suspended" in line or "Side job stopped:" in line]
        assert not bad_lines, f"Unexpected suspension warnings for #695 plural message: {bad_lines}"
        assert "waits: There are no oak logs left in the heap chest's store" in log_text, "Expected normal waits notification for #695"
        s.healthy()
        s.stop()
        report.update(editor=s.facts, world=s.world, arbor1=arbor1, arbor2=arbor2)
    (s.out / "report_arborist.json").write_text(json.dumps(report, indent=2), "utf-8")


def run_wall(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")
        s.command("testsite batch12_campwall_setup", "Site ready.")

        def arm_wall():
            try:
                return json.loads(s.command("testsite batch12_campwall_arm", "nextAfterNoPlace"))
            except AssertionError:
                time.sleep(0.5)
                return False

        noplace = wait(arm_wall, 30, "Wallstead 6-member camp admission to run #690 craft-no-place test")
        print("  #690 WatchHomes craft-no-place result:", noplace, flush=True)
        assert noplace["nextAfterNoPlace"] == 0 and noplace["penSuppressed"] is True, noplace

        saw_wall_planned = False
        saw_piece_0 = False
        started_wall_at = time.monotonic()

        def piece0_started():
            nonlocal saw_wall_planned, saw_piece_0
            st = json.loads(s.command("testsite batch12_campwall_status", "wallParts"))
            assert st["freeBeds"] >= 1, f"Expected >= 1 free indoor bed for #686, got {st}"
            assert st["strayNonWall"] == 0, f"Concurrent stray building planned alongside wall (#694): {st}"
            if st["liningActive"] or st["wallThinking"]:
                assert not st["homeThinking"], f"Concurrent homeThinking while wall planning (#694): {st}"
            if st["wallParts"] > 0 and not saw_wall_planned:
                saw_wall_planned = True
                print(f"  Wallstead planned {st['wallParts']} wall parts in {time.monotonic() - started_wall_at:.1f}s with freeBeds={st['freeBeds']}", flush=True)
            if len(st["wallBuildings"]) >= 1 and not saw_piece_0:
                saw_piece_0 = True
                print("  Wall piece 0 started:", st["wallBuildings"], "nextWallZero=", st["nextWallZero"], "nextHouseDelta=", st["nextHouseDelta"], flush=True)
                assert st["nextWallZero"] is True, f"Expected nextWall=0 on WatchWall build (#693): {st}"
                assert st["nextHouseDelta"] <= 0.1, f"Expected bedless wall piece NOT to push nextHouse=Hour+1 (#693): {st}"
                return st
            time.sleep(0.5)
            return False

        wall0 = wait(piece0_started, 120, "6-person 7-bed camp to plan wall (#686) and start piece 0 (#693/#694)")

        # Complete piece 0 blocks in world and confirm piece 1 begins quickly (< 35s, proving #693 & #694 end-to-end).
        s.command("testsite batch12_finish_wall0", "Finished wall0")
        t_done0 = time.monotonic()

        def piece1_started():
            st = json.loads(s.command("testsite batch12_campwall_status", "wallParts"))
            assert st["strayNonWall"] == 0, f"Concurrent stray building during wall transition (#694): {st}"
            if len(st["wallBuildings"]) >= 2 and any(b["done"] for b in st["wallBuildings"]):
                return st
            time.sleep(0.5)
            return False

        wall1 = wait(piece1_started, 35, "piece 1 to start promptly (< 35s, not 1h) after piece 0 completes (#693/#694)")
        transition_s = time.monotonic() - t_done0
        print(f"  Wall piece 1 started in {transition_s:.1f}s after piece 0 completed:", wall1["wallBuildings"], flush=True)

        time.sleep(4)
        s.command("gamemode spectator", "")
        s.aim((512064.5, 4.0, 512021.5), (512064.5, 11.0, 512035.0))
        s.photo("batch12-campwall")
        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad_lines = [line for line in log_text.splitlines() if "Village Society Sim suspended" in line or "Side job stopped:" in line]
        assert not bad_lines, f"Unexpected suspension warnings in wall trial: {bad_lines}"
        s.healthy()
        s.stop()
        report.update(editor=s.facts, world=s.world, noplace=noplace, wall0=wall0, wall1=wall1, transition_s=round(transition_s, 2))
    (s.out / "report_wall.json").write_text(json.dumps(report, indent=2), "utf-8")


def main(simulation, mode="all"):
    if mode in ("all", "arborist"):
        run_arborist(simulation)
    if mode in ("all", "wall"):
        run_wall(simulation)
    print("PASS personal worlds and mods unchanged.", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe and optional mode [all|arborist|wall].")
    mode = sys.argv[2] if len(sys.argv) == 3 else "all"
    if mode not in ("all", "arborist", "wall"):
        raise SystemExit("Mode must be all, arborist, or wall.")
    try:
        main(Path(sys.argv[1]), mode)
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

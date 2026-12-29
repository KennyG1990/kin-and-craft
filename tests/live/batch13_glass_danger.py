r"""Live trial for Batch 13 Glassworks & Danger Pit Fixes (#673, #675, #683, #705):
- #675: camp glassworks packs 36 starting firebricks; broken bloomery with <12 bricks stops hoarding quartz/charcoal
- #673: dead glassmaker's cold non-empty bloomery is taken down by survivor and returned to chest; hired replacement glass2 finds remembered site, rebuilds, and fires glass
- #683: furnace clear activity/memory uses "glass" and "from the old furnace" (never "glasss" or "|'s store")
- #705: fleeing villager next to reachable steep open pit with drifter opposite flees along high ground (never into pit) and Walker slows on steep drop/water

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch13_glass_danger.py run/local-gemini/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import arrive, join
from trades import TRADES

ARTIFACT_DIR = ROOT / "run/live/batch13_proof"
BED1 = (512062, 3, 512021)
BED2 = (512064, 3, 512021)
STAND1 = (512062.5, 3, 512018.5)
STAND2 = (512064.5, 3, 512018.5)


def slow_command(s, text, expected, timeout=45):
    chat = s.out / "data/Logs/client-chat.log"
    before = chat.stat().st_size if chat.exists() else 0
    replies = s.api("command", {"text": "/" + text, "wait_ms": 1500})["replies"]
    if not any(r["type"] == "CommandError" or (r["type"] == "CommandSuccess" and expected in r["text"]) for r in replies):
        def late():
            if not chat.exists():
                return None
            chunk = chat.read_bytes()[before:].decode("utf-8", "replace").splitlines()
            hits = [line for line in chunk if "[Chat] " in line and (expected in line or "For help, type" in line)]
            return hits or None
        try:
            lines = wait(late, timeout, f"/{text} answer")
            replies += [dict(type="CommandSuccess", text=line.split("[Chat] ", 1)[-1].rsplit(" @ ", 1)[0]) for line in lines]
        except TimeoutError:
            pass
    print("/" + text, "->", [r["text"] for r in replies], flush=True)
    for r in replies:
        if r["type"] == "CommandSuccess" and expected in r["text"]:
            return r["text"]
    raise AssertionError(f"/{text} did not answer {expected!r}: {replies}")


def main(simulation):
    began = time.monotonic()
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 10", "")
        s.command("time calendarspeedmul 1", "")

        # --- 1. #675: Starting firebricks pack == 36 equivalent (1 base + 1 chimney + 24 spares) ---
        g36 = json.loads(slow_command(s, "testsite batch13_glass36_check", "startingBricks"))
        print("  #675 36-brick camp pack:", g36, flush=True)
        assert (
            g36["startingBricks"] == 36
            and g36["spareBricks"] == 24
            and g36["campBase"] == 1
            and g36["campChimney"] == 1
            and g36["campFirebricks"] == 24
            and g36["totalBrickEquivalent"] == 36
        ), g36

        # --- 2. #675: Broken bloomery + <12 bricks stops hoarding quartz/charcoal ---
        slow_command(s, "testsite batch13_glass_low_setup", "Site ready.")
        s.api("teleport", dict(x=512062.5, y=4.0, z=512018.5))
        s.command("gamemode survival", "")
        time.sleep(0.5)
        glass1 = arrive(s, TRADES["glass"][0], 512062.5, 512018.5)
        s.command("villagepact found Glassvale", "Founded Glassvale.")
        s.command("villagepact newcomer off", "Nobody new comes to Glassvale.")
        join(s, glass1, "glass stay", "Glassmaking", BED1, stand=STAND1)

        baker1 = arrive(s, TRADES["baker"][0], 512064.5, 512018.5)
        join(s, baker1, "baker stay", "Baking", BED2, stand=STAND2)

        wait(lambda: "Armed broken bloomery." in s.api("command", {"text": "/testsite batch13_glass_low_arm", "wait_ms": 600})["replies"][0]["text"],
             30, "glass1 workplace binding to remember bloomery site")

        def low_bricks_halted():
            st = json.loads(s.command("testsite batch13_glass_low_status", "lacking"))
            if st["canWorkGlass"] is False and "12 firebricks" in st["lacking"]:
                return st
            time.sleep(0.5)
            return None

        low = wait(low_bricks_halted, 45, "glassmaker to detect <12 bricks and stop hoarding quartz/charcoal (#675)")
        time.sleep(4)
        low = json.loads(s.command("testsite batch13_glass_low_status", "lacking"))
        print("  #675 <12 bricks non-hoarding check:", low, flush=True)
        assert low["canWorkGlass"] is False and low["supplyQuartz"] == 0 and low["supplyCharcoal"] == 0, low

        # --- 3. #673 + #683: Kill glassmaker -> baker clears cold non-empty furnace -> replacement glass2 rebuilds & smelts ---
        s.command("testsite batch13_glass_dead_setup", "Killed glassmaker")

        seen_texts = []

        def furnace_cleared():
            st = json.loads(s.command("testsite batch13_glass_dead_status", "bloomeryPresent"))
            for txt in (st["bakerActivity"], st["bakerMemory"]):
                if txt and txt not in seen_texts:
                    seen_texts.append(txt)
                    print("    baker:", txt, flush=True)
                assert "glasss" not in txt.lower() and "|'s store" not in txt, f"Broken #683 phrasing: {txt}"
            if not st["bloomeryPresent"] and st["storedGlass"] >= 2:
                return st
            time.sleep(0.5)
            return None

        cleared = wait(furnace_cleared, 90, "surviving baker to dismantle abandoned bloomery and store contents (#673)")
        print("  #673/#683 furnace cleared:", cleared, "phrases:", seen_texts, flush=True)
        assert any("old furnace" in t for t in seen_texts), f"Expected 'old furnace' phrase (#683): {seen_texts}"

        # Hire replacement Glassmaker #2 onto freed BED1 with bricks + quartz + charcoal and verify full rebuild + firing!
        s.command("testsite batch13_glass_prep_hire2", "Site ready for glass2.")
        glass2 = arrive(s, TRADES["glass"][0], 512062.5, 512018.5)
        join(s, glass2, "glass stay", "Glassmaking", BED1, stand=STAND1)

        fast = False

        def glass2_delivered():
            nonlocal fast
            st = json.loads(s.command("testsite batch13_glass_dead_status", "glassStoreGlass"))
            act = st["glass2Activity"] or ""
            if act and act not in seen_texts:
                seen_texts.append(act)
                print("    glass2:", act, flush=True)
            assert "glasss" not in act.lower() and "|'s store" not in act, f"Broken #683 phrasing on glass2: {act}"
            burning = "h left" in act or act == "Sleeping"
            if burning != fast:
                fast = burning
                s.command(f"time calendarspeedmul {8 if fast else 1}", "")
            if st["glassStoreGlass"] >= 2 and "Deliver" not in act:
                return st
            time.sleep(0.75)
            return None

        rebuilt = wait(glass2_delivered, 240, "replacement glass2 to rebuild at remembered bloomery site and smelt glass (#673/#675)")
        print("  #673/#675 replacement glass2 rebuilt and delivered:", rebuilt, flush=True)
        if fast:
            s.command("time calendarspeedmul 1", "")

        s.command("gamemode spectator", "")
        s.aim((512055.0, 4.0, 512026.5), (512062.0, 8.0, 512034.5))
        time.sleep(0.5)
        s.photo("batch13-glassworks")
        shutil.copy2(s.out / "batch13-glassworks.png", ARTIFACT_DIR / "batch13-glassworks.png")

        # --- 4. #705: Drifter between villager and open side next to reachable steep open pit ---
        s.command("gamemode creative", "")
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")
        slow_command(s, "testsite batch13_pit_setup", "Site ready.")
        time.sleep(2.5)  # Let pit-rim cook finish Camp settle before spawning drifter.
        foe_info = json.loads(s.command("testsite batch13_pit_spawn_foe", "runnerId"))
        print("  #705 pit trial actors:", foe_info, flush=True)

        pit_samples = []
        t0 = time.monotonic()
        while time.monotonic() - t0 < 20.0:
            st = json.loads(s.command("testsite batch13_pit_status", "minY"))
            pit_samples.append(st)
            assert st["alive"] is True, f"Villager died during flee test: {st}"
            assert st["minY"] >= 8.5, f"Villager fled down into the open pit! {st}"
            time.sleep(0.25)

        final_pit = pit_samples[-1]
        saw_flee = any(
            "Running from" in (smp["activity"] or "") or "Looking out" in (smp["activity"] or "")
            for smp in pit_samples
        )
        print("  #705 final sample:", final_pit, "saw_flee=", saw_flee, flush=True)
        assert saw_flee, f"Expected villager to flee drifter; saw activities={[s['activity'] for s in pit_samples[:10]]}"
        hazard = json.loads(s.command("testsite batch13_walker_hazard", "dropHazard"))
        print("  #705 live Walker.HazardAhead check:", hazard, flush=True)
        assert hazard["dropHazard"] is True and hazard["flatHazard"] is False, hazard
        assert abs(hazard["slowed"] - 1.8) < 0.05 and abs(hazard["fast"] - 4.0) < 0.05, hazard

        s.command("gamemode spectator", "")
        s.aim((512031.0, 10.5, 512064.0), (512037.0, 18.0, 512082.0))
        time.sleep(0.5)
        s.photo("batch13-danger-pit")
        shutil.copy2(s.out / "batch13-danger-pit.png", ARTIFACT_DIR / "batch13-danger-pit.png")

        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        err_lines = [line for line in log_text.splitlines() if "[Error]" in line or "[Fatal]" in line]
        assert not err_lines, f"Server errors in log: {err_lines}"
        assert "glasss" not in log_text and "|'s store" not in log_text, "Broken #683 phrasing found in server-main.log"

        s.healthy()
        s.stop()

    report = {
        "editor": s.facts,
        "world": s.world,
        "minutes": round((time.monotonic() - began) / 60, 2),
        "glass36": g36,
        "glass_low": low,
        "glass_cleared": cleared,
        "glass_rebuilt": rebuilt,
        "pit_final": final_pit,
        "walker_hazard": hazard,
        "saw_flee": saw_flee,
    }
    (s.out / "report_batch13_glass_danger.json").write_text(json.dumps(report, indent=2), "utf-8")
    print("PASS Batch 13 glass & danger fixes verified live in", report["minutes"], "min", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]).resolve())
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

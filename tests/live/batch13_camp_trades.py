r"""Live trial for Batch 13 Camp & Trade Fixes (#657, #658, #660, #671, #685):
- #657: 2 unfinished firepit houses reserve 8 firewood in builder's trunk across cook/porridge errands; excess above 8 may be used
- #658: smith crafting at bench (!= trunk) does not block builder trunk part crafting; active trunk craft locks second trunk crafter
- #660: fresh camp within first minute does not assume unloaded treeless land has trees or begin a garden
- #685: 1-free-bed camp with 43 logs, 358 dry grass, and 4 empty chest slots triggers Ahead (5 empty waits)
- #671: smith and glassmaker skip charcoal without copper/quartz and never fetch charcoal out of each other's chests

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch13_camp_trades.py run/local-gemini/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait
from trades import chest

ARTIFACT_DIR = ROOT / "run/live/batch13_proof"
TRUNK = (512054, 3, 512024)
COOK_SUPPLY = (512071, 3, 512026)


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


def count_item(s, pos, path_short):
    return sum(n for name, n in chest(s, pos).values() if name == path_short)


def main(simulation):
    began = time.monotonic()
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")

        # --- 1. #657 + #658: Hearth firewood reservation across 2 unfinished houses & trunk-scoped craft lock ---
        slow_command(s, "testsite batch13_hearth_setup", "Site ready.")

        def hearth_ready():
            try:
                return json.loads(s.command("testsite batch13_hearth_check", "hearthFirewood"))
            except AssertionError:
                time.sleep(0.75)
                return None

        h1 = wait(hearth_ready, 60, "Hearthvale residents and workplaces to settle (#657/#658)")
        print("  #657/#658 check:", h1, flush=True)
        assert h1["hearthFirewood"] == 8, h1
        assert h1["trunkFirewood"] == 8, h1
        assert h1["cookErrandNull"] is True, f"Cook must not touch reserved 8 hearth firewood: {h1}"
        assert h1["smithUnblocked"] is True, f"Smith bench craft must not fail IsMakingAtChest: {h1}"
        assert h1["provideStarted"] is True and h1["builderMakes"], f"Smith bench craft blocked trunk Provide (#658): {h1}"
        assert h1["trunkLockWorks"] is True, f"Active trunk craft did not lock second crafter (#658): {h1}"

        # Confirm live server cook tick over 4 seconds leaves reserved 8 firewood untouched in trunk.
        time.sleep(4)
        assert count_item(s, TRUNK, "firewood") == 8, "Live cook drained reserved hearth firewood!"

        # Add +4 firewood (total 12 = 8 reserved + 4 excess) -> cook errand frees <= 4 and preserves >= 8.
        excess = json.loads(s.command("testsite batch13_hearth_excess", "trunkFirewood"))
        print("  #657 excess firewood check:", excess, flush=True)
        assert excess["trunkFirewood"] == 12, excess
        assert excess["cookHasErrand"] is True and 1 <= excess["errandCount"] <= 4, excess

        # Wait until live cook uses excess firewood while trunk retains at least 8!
        def cook_used_excess():
            left = count_item(s, TRUNK, "firewood")
            assert left >= 8, f"Trunk firewood fell below 8 reserved: {left}"
            if left < 12 or count_item(s, COOK_SUPPLY, "firewood") > 0:
                return {"trunkFirewoodAfter": left, "cookSupplyFirewood": count_item(s, COOK_SUPPLY, "firewood")}
            time.sleep(0.5)
            return None

        h2 = wait(cook_used_excess, 60, "live cook to draw excess firewood while preserving 8 hearth firewood (#657)")
        print("  #657 live cook excess result:", h2, flush=True)

        # --- 2. #660: First-minute unloaded terrain scan guard ---
        w60 = json.loads(s.command("testsite batch13_wooded60_check", "chunkLoaded"))
        print("  #660 unloaded first-minute guard:", w60, flush=True)
        assert w60["chunkLoaded"] is False, w60
        assert w60["wooded"] is False and w60["bare"] is True, w60
        assert w60["woodStartedValid"] is True, w60

        # --- 3. #685: 4-empty-slot threshold for Ahead house building ---
        slow_command(s, "testsite batch13_ahead685_setup", "Site ready.")
        ahead = json.loads(s.command("testsite batch13_ahead685_check", "aheadWith5"))
        print("  #685 ahead chest slot check:", ahead, flush=True)
        assert ahead["emptyBefore"] == 5 and ahead["aheadWith5"] is False, ahead
        assert ahead["emptyAfter"] == 4 and ahead["aheadWith4"] is True, ahead
        assert ahead["homeThinkingStarted"] is True, ahead

        # --- 4. #671: Smith/Glassmaker charcoal gating & coworker chest exclusion ---
        slow_command(s, "testsite batch13_charcoal_setup", "Site ready.")

        def p1_ready():
            try:
                return json.loads(s.command("testsite batch13_charcoal_p1", "smithErrandNull"))
            except AssertionError:
                time.sleep(0.75)
                return None

        c1 = wait(p1_ready, 60, "Forgevale smith and glassmaker workplaces to settle (#671)")
        print("  #671 phase 1 (no ore):", c1, flush=True)
        assert c1["smithStoreBound"] is True and c1["glassStoreBound"] is True, c1
        assert c1["smithErrandNull"] is True and c1["glassErrandNull"] is True, c1

        c2 = json.loads(s.command("testsite batch13_charcoal_p2", "glassErrandNull"))
        print("  #671 phase 2 (quartz present, charcoal only in smith chest):", c2, flush=True)
        assert c2["glassErrandNull"] is True, f"Glassmaker tried to take charcoal from smith chest: {c2}"

        c3 = json.loads(s.command("testsite batch13_charcoal_p3", "glassFrom"))
        print("  #671 phase 3 (charcoal added to shared heap):", c3, flush=True)
        assert c3["glassErrandNull"] is False and c3["glassFrom"] == "heap", c3

        def glass_fetched_from_heap():
            st = json.loads(s.command("testsite batch13_charcoal_p1", "glassSupplyCharcoal"))
            assert st["smithStoreCharcoal"] == 10, f"Smith store charcoal changed unexpectedly: {st}"
            if st["glassSupplyCharcoal"] >= 1:
                return st
            time.sleep(0.5)
            return None

        c_live = wait(glass_fetched_from_heap, 60, "live glassmaker to fetch charcoal from shared heap while leaving smith chest intact")
        print("  #671 live charcoal delivery:", c_live, flush=True)

        s.command("gamemode spectator", "")
        s.aim((512062.0, 4.0, 512025.0), (512062.0, 12.5, 512041.0))
        time.sleep(0.5)
        s.photo("batch13-camp-trades")
        shutil.copy2(s.out / "batch13-camp-trades.png", ARTIFACT_DIR / "batch13-camp-trades.png")

        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        err_lines = [line for line in log_text.splitlines() if "[Error]" in line or "[Fatal]" in line]
        assert not err_lines, f"Server errors in log: {err_lines}"

        s.healthy()
        s.stop()

    report = {
        "editor": s.facts,
        "world": s.world,
        "minutes": round((time.monotonic() - began) / 60, 2),
        "hearth": h1,
        "hearth_excess": excess,
        "hearth_live": h2,
        "wooded60": w60,
        "ahead685": ahead,
        "charcoal": {"p1": c1, "p2": c2, "p3": c3, "live": c_live},
    }
    (s.out / "report_batch13_camp_trades.json").write_text(json.dumps(report, indent=2), "utf-8")
    print("PASS Batch 13 camp & trade fixes verified live in", report["minutes"], "min", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]).resolve())
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

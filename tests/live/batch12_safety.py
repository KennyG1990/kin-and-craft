"""Live trial for Batch 12 Safety & Storage Hardening:
- #687: non-guard in bed with lit torch in slot 0 emits 0 light + LightHsv before Carrier init is read-only
- #776 Core follow-ups: Resident.Basket rejects aged/papyrus/padlocked baskets, accepts 8-slot reed basket,
  TradeBatch.Clear/SlotAt bounds-checks across 8-slot shrink without ArgumentOutOfRangeException, locked chest rejected
- #704: autonomous camp Clear keeps glass-plain panes in full trunk while evicting soil, and builder places all real glass panes

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch12_safety.py run/local-gemini/engine
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")

        # 1. #687 non-guard read-only LightHsv + torch in pack[0] while in bed.
        s.api("teleport", dict(x=512058, y=5, z=512026))
        told = s.command("testsite lampnonguard", "Lamp ")
        print("  lampnonguard:", told, flush=True)
        m = re.search(r"Lamp (\d+), in bed True, beforeNull True, afterNull True, preLight 0", told)
        assert m, told

        def seen():
            reply = " ".join(r["text"] for r in s.api("command", {"text": f".testlamp {m[1]}", "wait_ms": 500})["replies"])
            return re.search(r"Seen in bed True, light 0\b", reply)

        wait(seen, 30, "client to observe non-guard in bed with 0 light")
        time.sleep(3)
        assert s.editor()["gameRunning"], s.editor()["status"]
        s.healthy()

        s.command("gamemode spectator", "")
        s.aim((512058.5, 4.0, 512021.5), (512056.0, 5.5, 512025.0))
        s.photo("batch12-bedlight")
        print("PASS #687 non-guard LightHsv is read-only before init and emits 0 light in bed", flush=True)

        # 2. #776 Core follow-up storage checks (baskets row + 8-slot bounds + lock guards).
        s.command("gamemode creative", "")
        storage = json.loads(s.command("testsite batch12_storage", "reedAllowed"))
        print("  batch12_storage:", storage, flush=True)
        assert storage["types"]["reed"] == "reed", storage
        assert storage["types"]["aged"] == "aged", storage
        assert storage["types"]["papyrus"] == "papyrus", storage
        assert storage["reedAllowed"] is True and storage["reedSlots"] == 8, storage
        assert storage["agedRejected"] is True and storage["papyrusRejected"] is True, storage
        assert storage["lockedBasketRejected"] is True, storage
        assert storage["unlockedChestAllowed"] is True and storage["lockedChestRejected"] is True, storage
        assert 0 <= storage["clearRemappedSlot"] < 8 and storage["boundsThrewInvalidOp"] is True, storage

        s.command("gamemode spectator", "")
        s.aim((512043.0, 3.5, 512026.5), (512043.0, 6.2, 512031.5))
        s.photo("batch12-baskets")
        print("PASS #776 Core storage hardening verified live (reed/aged/papyrus/locked baskets + 8-slot remap)", flush=True)

        # 3. #704 glass protection across full trunk Clear + real small-house window build.
        s.command("gamemode creative", "")
        s.api("teleport", dict(x=512056, y=6, z=512014))
        s.command("testsite batch12_glass_setup", "Site ready.")

        def plan_glass_house():
            try:
                return s.command("testsite batch12_glass_plan", "Planned")
            except AssertionError:
                time.sleep(0.5)
                return False

        wait(plan_glass_house, 30, "Glasscamp builder admission to plan small-house")
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.5", "")

        def glass_done():
            st = json.loads(s.command("testsite batch12_glass_status", "glassPlaced"))
            assert st["heapGlass"] == 0, f"Glass panes leaked into heap chest: {st}"
            if (
                st["heapSoil"] > 0
                and st["windowTotal"] == 2
                and st["glassPlaced"] == 2
                and st["closedWithWall"] == 0
                and st["usedHasWindow"] is False
                and st["placedTotal"] >= 45
            ):
                return st
            time.sleep(1.0)
            return False

        glass_result = wait(glass_done, 180, "autonomous builder to protect window glass during Clear and build both real windows")
        print("  batch12_glass_status:", glass_result, flush=True)
        assert glass_result["heapSoil"] > 0, f"Expected Clear to move excess soil out of full trunk: {glass_result}"
        time.sleep(5)

        s.command("gamemode spectator", "")
        s.aim((512044.5, 4.0, 512027.0), (512048.5, 6.8, 512035.5))
        s.photo("batch12-glasshouse")
        print("PASS #704 window glass protected from full-trunk Clear and both windows built with real glass", flush=True)
        s.healthy()
        s.stop()

    (s.out / "report.json").write_text(
        json.dumps(dict(editor=s.facts, world=s.world, storage=storage, glass=glass_result), indent=2),
        "utf-8",
    )
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

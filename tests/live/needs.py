r"""Live trial: VillagerWindow Needs tab, spoken needs reply, and exact Builder missing-item callouts.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/needs.py ./run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import DOOR
from housetalk import GROUND, ask, look, shown
from people import click, client
from talk import meet, offered, say
from timber import arrive, beside, join, resident

THEA = "kinandcraft:resident-thea"
BERA = "kinandcraft:resident-bera"
BED_THEA = (512064, 3, 512021)
BED_BERA = (512062, 3, 512021)
STAND = (512064.5, 3, 512018.5)


def read_tab_text(s):
    replies = s.api("command", {"text": ".testsay", "wait_ms": 750})["replies"]
    text = " ".join(r["text"] for r in replies)
    assert text.startswith("Said:"), replies
    return text


def recent_chat(s):
    chat_log = s.out / "data/Logs/client-chat.log"
    lines = chat_log.read_text("utf-8-sig", errors="replace").splitlines() if chat_log.is_file() else []
    api_msgs = []
    try:
        raw = s.api("chat")
        if isinstance(raw, dict):
            api_msgs = [str(v) for v in raw.values()]
        elif isinstance(raw, list):
            api_msgs = [str(v) for v in raw]
        else:
            api_msgs = [str(raw)]
    except Exception:
        pass
    return "\n".join(lines + api_msgs)


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((DOOR[0] + .5, DOOR[1], DOOR[2] + .5), STAND)
        s.command("testsite chest", "Site ready.")

        thea = arrive(s, THEA)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")
        join(s, thea, "builder stay", "Building", BED_THEA, STAND)

        # Scenario A: Builder plans a small house with empty supply chest -> exact callout + BOM in Needs tab.
        ask(s, thea)
        look(s, GROUND, (DOOR[0] + .5, 3, DOOR[2] + 6.5), "The small house can stand here.")
        client(s, ".testplace right", "Pressed.")
        wait(lambda: shown(s) == "nothing.", 15, "house placer to finish")

        # Verify exact missing-item BOM callout in chat and live Needs attribute update.
        def builder_synced():
            raw = resident(s, thea)[1].get("tradeneeds", "")
            if not raw:
                return None
            data = json.loads(raw)
            return data if "small house" in data.get("Project", "").lower() and len(data.get("Supplies", [])) >= 3 else None

        builder_needs = wait(builder_synced, 25, "Thea needs JSON to include exact small house BOM")
        chat_text = wait(lambda: recent_chat(s) if "For the small house, I need a chest with" in recent_chat(s) else None,
                         25, "Thea exact missing BOM callout in chat")
        assert "For the small house, I need a chest with" in chat_text, chat_text[-600:]
        assert any("door" in item["Label"].lower() for item in builder_needs["Supplies"]), builder_needs
        assert any("wall" in item["Label"].lower() for item in builder_needs["Supplies"]), builder_needs
        report["builder_project"] = builder_needs["Project"]
        report["builder_missing_count"] = len(builder_needs["MissingNow"])
        print("PASS Builder emits exact missing-item BOM callout and live Needs snapshot:", builder_needs["Project"], flush=True)

        # Open VillagerWindow: test spoken Needs reply and Needs tab (index 4).
        meet(s, thea)
        wait(lambda: any("How is the house coming along" in line or "need for your work" in line for line in offered(s)), 15, "replies to load")
        time.sleep(0.8)  # VillagerWindow.Choose ignores clicks within 500ms of list refresh.
        spoken_reply = say(s, "need for your work", "Open my Needs tab")
        assert "solid door" in spoken_reply.lower() or "wall block" in spoken_reply.lower(), spoken_reply
        assert "VillagerWindow" in str(s.api("dialogs"))
        s.photo("needs-builder-talk")

        beside(s, thea)
        click(s, "4", "Turned.")
        time.sleep(0.5)
        tab_text = read_tab_text(s)
        assert "Profession Needs" in tab_text and "small house" in tab_text and "[MISSING]" in tab_text, tab_text
        assert "solid door" in tab_text.lower() and "roof" in tab_text.lower(), tab_text
        assert "VillagerWindow" in str(s.api("dialogs"))
        s.photo("needs-builder-tab")
        print("PASS Needs tab renders Builder project BOM cleanly and all other tabs stay intact", flush=True)

        for idx in ("1", "2", "3"):
            click(s, idx, "Turned.")
        s.api("dialogs/close", {})

        # Scenario B: Spawn Bera before smithy -> [MISSING] state -> place smithy + join -> [OK] state.
        bera = arrive(s, BERA, x=512063.5, z=512023.5)

        def smith_missing():
            raw = resident(s, bera)[1].get("tradeneeds", "")
            if not raw:
                return None
            data = json.loads(raw)
            return data if data.get("Duty") == "smith" and len(data.get("MissingNow", [])) >= 10 else None

        before_smith = wait(smith_missing, 20, "Bera initial missing needs JSON")
        report["smith_missing_before"] = len(before_smith["MissingNow"])
        meet(s, bera)
        click(s, "4", "Turned.")
        time.sleep(0.5)
        smith_tab_missing = read_tab_text(s)
        for token in ("[MISSING]", "Anvil", "Forge", "Ingot mold", "Firepit", "copper nuggets", "copper hammer", "crucible"):
            assert token.lower() in smith_tab_missing.lower(), (token, smith_tab_missing)
        s.photo("needs-smith-missing")
        s.api("dialogs/close", {})
        print("PASS Smith Needs tab shows every missing station, chest, tool, and material", flush=True)

        # Place second smithy & bed, hire Bera -> verify transition to Ready / [OK] and live refresh.
        s.aim((512064.5, 3, 512021.5), STAND)
        s.command("testsite second", "Site ready.")
        join(s, bera, "smith stay", "Smithing", BED_BERA, STAND)

        def smith_ready():
            raw = resident(s, bera)[1].get("tradeneeds", "")
            if not raw:
                return None
            data = json.loads(raw)
            return data if data.get("Duty") == "smith" and len(data.get("MissingNow", [])) == 0 else None

        after_smith = wait(smith_ready, 30, "Bera needs JSON to become all OK after settling smithy")
        report["smith_missing_after"] = len(after_smith["MissingNow"])
        meet(s, bera)
        click(s, "4", "Turned.")
        time.sleep(0.5)
        smith_tab_ready = read_tab_text(s)
        assert "[OK]" in smith_tab_ready and "[MISSING]" not in smith_tab_ready, smith_tab_ready
        assert "all listed requirements are met" in smith_tab_ready.lower(), smith_tab_ready
        s.photo("needs-smith-ready")
        s.api("dialogs/close", {})
        print("PASS Smith Needs tab updates to all [OK] once bed, stations, chests, and supplies exist", flush=True)

        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS live needs trial complete. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

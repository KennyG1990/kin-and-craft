"""Live trial: a villager clears an occupied station on order abort so the next order works (#157).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/clearstation.py run/local-gemini/engine

Pia starts cooking spelt porridge so the clay pot, spelt grain, and firewood sit inside the
firepit. Once the trial cools the firepit and ends the agreement, Pia must put back her carried
tools AND empty the firepit back into the supply chest without losing any pot, grain, or tools.
Then Pia joins again and finishes a second cook order in the same firepit.
"""
from collections import Counter
import json
from pathlib import Path
import re
import sys

from editor import ROOT, Refused, Session, wait
from timber import BED, beside, entity, hire, join, resident
from trades import SHELF, SUPPLY, chest

PIA = "kinandcraft:resident-pia"
FIREPIT = (512074, 3, 512014)


def firepit_slots(s):
    return s.api("block?x={}&y={}&z={}".format(*FIREPIT))["server"]["inventory"]["slots"]


def supply_counts(s):
    totals = Counter()
    for name, count in chest(s, SUPPLY).values():
        totals[name] += count
    return dict(totals)


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        pia = hire(s, "cook", PIA, "cook stay", "Cooking", 10)
        wait(lambda: "(cooking)" in s.command("villagepact workplace", "").lower(), 20, "Pia to settle kitchen")
        person = pia[1]
        before = supply_counts(s)
        s.command("time calendarspeedmul 1", "")
        beside(s, pia)
        s.command(f"villagepact cook {person}", "Cooking ordered.")

        wait(lambda: "cooking spelt porridge" in (resident(s, pia)[1].get("activity") or "").lower(),
             90, "Pia to load the firepit and start cooking")
        assert any(slot["count"] > 0 for slot in firepit_slots(s)), firepit_slots(s)
        print("PASS firepit is loaded and cooking:", resident(s, pia)[1].get("activity"), flush=True)

        s.command("testsite dousefire", "Site ready.")
        chat_text = (s.out / "data/Logs/client-chat.log").read_text("utf-8-sig", errors="replace")
        ticket = re.findall(r"Joined Trial\. Receipt ([0-9a-f]{32})", chat_text)[-1]
        s.command(f"villagepact end {ticket}", "Agreement ended.")

        wait(lambda: resident(s, pia)[1].get("job") == "done" and
             resident(s, pia)[1].get("result") == "order returned",
             120, "Pia to return tools and clear the firepit")
        assert all(slot["count"] == 0 for slot in firepit_slots(s)), firepit_slots(s)
        after = supply_counts(s)
        for item in ("claypot-blue-fired", "bowl-blue-fired", "grain-spelt", "firestarter"):
            assert after.get(item, 0) == before.get(item, 0), (item, before, after)
        report["conserved"] = after
        beside(s, pia)
        s.photo("clearstation-recovered")
        print("PASS Pia emptied the firepit cleanly back to supply with all items conserved", flush=True)

        s.command("testsite addfirewood", "Site ready.")
        at = entity(s, pia)
        join(s, pia, "cook stay", "Cooking", BED, talk=(at["x"], at["y"], at["z"] + 1.5))
        wait(lambda: "(cooking)" in s.command("villagepact workplace", "").lower(), 20, "Pia to resettle kitchen")
        earlier = resident(s, pia)[1]["cookOrder"]
        beside(s, pia)
        s.command(f"villagepact cook {person} {earlier}", "Cooking ordered.")
        wait(lambda: resident(s, pia)[1].get("job") == "done" and
             resident(s, pia)[1].get("result") == "deposit completed" and
             not resident(s, pia)[1].get("unsettled"), 180, "Pia to complete second cook order in cleared firepit")
        porridge = sum(count for name, count in chest(s, SHELF).values() if name == "bowl-blue-meal")
        assert porridge == 1, chest(s, SHELF)
        beside(s, pia)
        s.photo("clearstation-second-order")
        report["porridge"] = porridge
        s.healthy()
        s.stop()
        print("PASS second cook order completed cleanly in the cleared firepit", flush=True)
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

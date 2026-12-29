"""Live trial: foot-only bed access (#180) and workplace chest preservation on swap (#181).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/footbed.py run/local-gemini/engine

Part A (#180): places three beds against a wall so the middle one is only free at its foot, hires
Pia onto that middle bed, waits until Pia sleeps there, wakes Pia up, and confirms Pia steps onto
the clear cell beside the foot rather than inside the wall or onto another bed.

Part B (#181): switches Pia's supply chest while keeping a healthy store chest even when an empty
chest is closer, and replaces the old store chest only after filling all 16 slots of it.
"""
import json
import math
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from people import click, clock, meet
from timber import arrive, entity, join, resident

PIA = "kinandcraft:resident-pia"
BED = (512064, 3, 512021)
BED_STAND = (512064.5, 3, 512025.5)
FIREPIT = (512074, 3, 512014)
SUPPLY_A = (512077, 3, 512012)
SUPPLY_B = (512078, 3, 512014)
STORE_S = (512071, 3, 512011)
CLOSER_E = (512075, 3, 512011)


def kitchen(s):
    match = re.search(r"\(cooking\): (.*)", s.command("villagepact workplace", ""))
    return match[1] if match else ""


def main(simulation):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((BED[0] + .5, 3.4, BED[2] + .5), BED_STAND)
        s.command("testsite footbeds", "Site ready.")
        s.command("testsite cookswap", "Site ready.")

        pia = arrive(s, PIA, x=512068.5, z=512024.5)
        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")
        pia_at = entity(s, pia)
        join(s, pia, "cook stay", "Cooking", BED, BED_STAND, talk=(pia_at["x"], pia_at["y"], pia_at["z"] + 1.5))

        wait(lambda: "supply chest at 78, 3, 14, store chest at 71, 3, 11" in kitchen(s), 20, "Pia to get a kitchen")
        report["initial_kitchen"] = kitchen(s)
        print("PASS hired Pia onto middle foot-only bed with kitchen:", report["initial_kitchen"], flush=True)

        # Part A (#180): sleep in foot-only bed and dismount onto clear floor at its foot.
        s.command("testsite traits:earlyriser,shortsleeper", "Site ready.")
        meet(s, pia)
        before_bedtime = resident(s, pia)[1].get("bedtime")
        click(s, "1 -0.5", "Turned.")
        wait(lambda: resident(s, pia)[1].get("bedtime") not in (None, before_bedtime), 10, "adjusted bedtime")
        bedtime = float(resident(s, pia)[1]["bedtime"])
        s.api("dialogs/close", {})

        s.command("time set " + clock(bedtime - .4), "")
        s.command("time calendarspeedmul 2", "")
        wait(lambda: resident(s, pia)[1].get("activity") == "Sleeping", 120, "Pia to sleep in foot-only bed")
        sleeping = entity(s, pia)
        s.aim((BED[0] + .5, 3.5, BED[2] + .8), (512064.5, 3.6, 512025.5))
        s.photo("footbed-sleeping")
        report["sleeping_pos"] = [round(sleeping["x"], 2), round(sleeping["y"], 2), round(sleeping["z"], 2)]
        print("PASS Pia slept in the enclosed middle bed at", report["sleeping_pos"], flush=True)

        before_left = float(resident(s, pia)[1].get("bedLeft") or 0)
        s.command("time add 7", "")
        s.command("time calendarspeedmul 1", "")
        wait(lambda: resident(s, pia)[1].get("activity") != "Sleeping" and
             float(resident(s, pia)[1].get("bedLeft") or 0) > before_left, 60, "Pia to wake up")
        awake = entity(s, pia)
        cx, cy, cz = math.floor(awake["x"]), math.floor(awake["y"]), math.floor(awake["z"])
        assert cy == 3 and cz != 512020 and not (512063 <= cx <= 512065 and 512021 <= cz <= 512022) and cz >= 512023, awake
        s.aim((BED[0] + .5, 3.5, BED[2] + 1.5), (512067.5, 3.6, 512026.5))
        s.photo("footbed-awake")
        report["awake_pos"] = [round(awake["x"], 2), round(awake["y"], 2), round(awake["z"], 2)]
        print("PASS Pia woke up onto clear bedside floor at", report["awake_pos"], flush=True)

        # Part B (#181): changing supply keeps healthy old store even when empty chest is closer;
        # full old store is replaced automatically and announced.
        s.command("testsite cookcloser", "Site ready.")
        s.choose(SUPPLY_A, (512077.5, 3, 512014.5), "villagepact supply", "Selected supply")
        swap_reply = s.choose(FIREPIT, (512074.5, 3, 512016.5), f"villagepact workplace {pia[1]}",
                              "Pia uses the supply chest at 77, 3, 12")
        assert "store chest" not in swap_reply and "75, 3, 11" not in swap_reply, swap_reply
        wait(lambda: "supply chest at 77, 3, 12, store chest at 71, 3, 11" in kitchen(s), 10, "store kept at S")
        report["kept_store_reply"] = swap_reply
        print("PASS changing supply kept old store despite closer empty chest:", swap_reply, flush=True)

        s.command("testsite fillcookstore", "Site ready.")
        s.choose(SUPPLY_B, (512078.5, 3, 512016.5), "villagepact supply", "Selected supply")
        replace_reply = s.choose(FIREPIT, (512074.5, 3, 512016.5), f"villagepact workplace {pia[1]}",
                                 "Pia uses the supply chest at 78, 3, 14")
        assert "store chest at 75, 3, 11" in replace_reply, replace_reply
        wait(lambda: "supply chest at 78, 3, 14, store chest at 75, 3, 11" in kitchen(s), 10, "full store replaced by E")
        report["replaced_store_reply"] = replace_reply
        print("PASS full old store replaced automatically with closer empty chest:", replace_reply, flush=True)

        log = s.out / "data/Logs/server-main.log"
        bad = [line for line in log.read_text("utf-8-sig", errors="replace").splitlines()
               if ("[Warning]" in line or "[Error]" in line) and
               any(w in line for w in ("Village Society Sim suspended", "bed", "workplace"))]
        assert not bad, bad
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

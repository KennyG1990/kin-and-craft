r"""Live trial for #672 Potter Firebricks for the Glassmaker:
- Scenario 1 (Priority + Natural Fire Clay):
  With potter target 1 bowl and 14 burned firebricks at the bloomery (deficit 10),
  Tala autonomously makes 1 blue clay bowl FIRST, then crafts 10 raw firebricks
  from 40 fire clay, fires all 10 in the sheltered pit kiln, and stores them
  (bringing village total to 24 and stopping).
- Scenario 2 (Full Synthetic Fire-Clay Pipeline):
  With no fire clay or raw bricks and 16 burned firebricks (deficit 8),
  Tala autonomously calcines flint over charcoal at the firepit, grinds calcined
  flint at the quern into powdered flint, mixes 32 blue clay + 4 powdered flint
  into 32 fire clay, crafts 8 raw firebricks, fires them in the pit kiln, and
  stores all 8 burned firebricks (bringing village total to 24).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch14_firebricks.py run/sim-v61-rc2/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Session, wait
from timber import arrive, join

ARTIFACT_DIR = ROOT / "run/live/batch14_proof"
POTTER_CODE = "kinandcraft:resident-tala"
GLASS_CODE = "kinandcraft:resident-enno"
BED1 = (512062, 3, 512022)
BED2 = (512066, 3, 512022)
STAND1 = (512062.5, 3, 512023.5)
STAND2 = (512066.5, 3, 512023.5)


def status(s):
    return json.loads(s.command("testsite batch14_status", "totals"))


def potter_row(st):
    return next((r for r in st["residents"] if r["trade"] == "Potter"), None)


def run_synth(s, began):
    print("--- Running Scenario 2 (Full Synthetic Fire-Clay Pipeline) ---", flush=True)
    events2 = {"calcined": False, "powdered": False, "clay_made": False, "raw_made": False, "kiln_lit_8": False, "last_act": ""}
    speed = [0.5]

    def set_speed(mul):
        if speed[0] != mul:
            try:
                s.command(f"time calendarspeedmul {mul}", str(mul))
                speed[0] = mul
            except OSError as err:
                print(f"  (retrying speed {mul} after {err})", flush=True)

    def poll2():
        st = status(s)
        p = potter_row(st)
        act = p["activity"] or ""
        if act != events2["last_act"]:
            events2["last_act"] = act
            print(f"  [S2 {time.monotonic()-began:5.0f}s] Tala: {act} | flint={st['totals']['flint']} calc={st['totals']['calcined-flint']} pow={st['totals']['powder-flint']} clayF={st['totals']['clay-fire']} raw={st['totals']['rawbrick-fire']} br={st['totals']['burnedbrick-fire']}", flush=True)
        assert p["job"] != "blocked", f"Tala blocked in S2: {st}"
        if (st["totals"]["calcined-flint"] > 0 or "Calcining flint" in act) and not events2["calcined"]:
            events2["calcined"] = True
            print("  PASS S2 calcined flint observed", flush=True)
        if (st["totals"]["powder-flint"] > 0 or "Grinding calcined flint" in act) and not events2["powdered"]:
            events2["powdered"] = True
            print("  PASS S2 powdered flint observed", flush=True)
        if (st["totals"]["clay-fire"] > 0 or "Making fire clay" in act) and not events2["clay_made"]:
            events2["clay_made"] = True
            print("  PASS S2 synthetic fire clay crafted", flush=True)
        if (st["totals"]["rawbrick-fire"] > 0 or "Making raw fireclay brick" in act) and not events2["raw_made"]:
            events2["raw_made"] = True
            print("  PASS S2 raw firebricks crafted", flush=True)
        bricks_stored = st["byChest"]["potterStore"].get("burnedbrick-fire", 0)
        if bricks_stored >= 8 and st["totals"]["burnedbrick-fire"] == 24 and p["job"] == "done":
            return st
        kiln = st["kiln"]
        fp = st["firepit"]
        if kiln and kiln["lit"]:
            if kiln["item"] == "rawbrick-fire" and kiln["count"] == 8 and not events2["kiln_lit_8"]:
                events2["kiln_lit_8"] = True
                print("  PASS S2 kiln lit with 8 rawbrick-fire", flush=True)
            set_speed(8)
        elif fp and fp["burning"]:
            set_speed(0.5)
        else:
            set_speed(0.5)
        time.sleep(0.5)
        return None

    res2 = wait(poll2, 1200, "Scenario 2: full synthetic fire-clay -> 8 burned firebricks")
    set_speed(0.5)
    assert all(events2[k] for k in ("calcined", "powdered", "clay_made", "raw_made", "kiln_lit_8")), events2
    assert res2["totals"]["burnedbrick-fire"] == 24, res2["totals"]
    assert res2["byChest"]["potterStore"].get("burnedbrick-fire", 0) == 8, res2["byChest"]
    assert res2["firepit"]["fuel"] == "", res2["firepit"]
    s.aim((512063.0, 3.5, 512017.0), (512059.0, 6.0, 512023.0))
    time.sleep(0.3)
    s.photo("batch14-synth-done")
    shutil.copy2(s.out / "batch14-synth-done.png", ARTIFACT_DIR / "batch14-synth-done.png")
    print("PASS Scenario 2 complete (synthetic clay -> 8 burnedbrick-fire stored, village total = 24)", flush=True)


def main(simulation, mode="all"):
    began = time.monotonic()
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 8", "")
        s.command("time calendarspeedmul 0.5", "")
        s.command("testsite batch14_setup", "Site ready.")
        if mode == "synth":
            s.command("testsite batch14_synth_setup", "Site ready.")

        s.api("teleport", dict(x=512064.5, y=4.0, z=512024.0))
        time.sleep(0.4)
        tala = arrive(s, POTTER_CODE, 512062.5, 512023.5)
        s.command("villagepact found Kilnvale", "Founded Kilnvale.")
        s.command("villagepact newcomer off", "Nobody new comes to Kilnvale.")
        s.command("villagepact keep 0", "The village keeps")
        s.command("villagepact keep potter 1", "The village keeps")
        join(s, tala, "potter stay", "Pottery", BED1, stand=STAND1)

        enno = arrive(s, GLASS_CODE, 512066.5, 512023.5)
        join(s, enno, "glass stay", "Glassmaking", BED2, stand=STAND2)

        s.command("gamemode spectator", "")
        s.aim((512066.0, 3.5, 512014.5), (512062.0, 6.0, 512020.0))
        time.sleep(0.4)

        wait(lambda: "potter" in s.command("villagepact workplace", "").lower() and "glass" in s.command("villagepact workplace", "").lower(),
             30, "Tala and Enno to settle workplaces")
        print("PASS workplaces settled", flush=True)

        if mode == "synth":
            run_synth(s, began)
            print(f"PASS batch14_firebricks synth complete in {(time.monotonic()-began)/60:.2f} min", flush=True)
            return

        # Scenario 1: bowl FIRST, then 10 firebricks from fire clay -> total 24.
        events1 = {"bowl_first": False, "kiln_lit_10": False, "last_act": ""}
        speed = [0.5]

        def set_speed(mul):
            if speed[0] != mul:
                try:
                    s.command(f"time calendarspeedmul {mul}", str(mul))
                    speed[0] = mul
                except OSError as err:
                    print(f"  (retrying speed {mul} after {err})", flush=True)

        def poll1():
            st = status(s)
            p = potter_row(st)
            act = p["activity"] or ""
            if act != events1["last_act"]:
                events1["last_act"] = act
                print(f"  [S1 {time.monotonic()-began:5.0f}s] Tala: {act} | bricks={st['totals']['burnedbrick-fire']} raw={st['totals']['rawbrick-fire']} clayF={st['totals']['clay-fire']} bowl={st['totals']['bowl-blue-fired']}", flush=True)
            assert p["job"] != "blocked", f"Tala blocked in S1: {st}"
            bowls = st["byChest"]["potterStore"].get("bowl-blue-fired", 0)
            bricks_stored = st["byChest"]["potterStore"].get("burnedbrick-fire", 0)
            if bowls >= 1 and bricks_stored == 0 and not events1["bowl_first"]:
                events1["bowl_first"] = True
                print("  PASS S1 priority: 1 blue bowl stored BEFORE any firebricks", flush=True)
            if bricks_stored >= 10 and st["totals"]["burnedbrick-fire"] == 24 and bowls >= 1 and p["job"] == "done":
                return st
            kiln = st["kiln"]
            if kiln and kiln["lit"]:
                if kiln["item"] == "rawbrick-fire" and kiln["count"] == 10 and not events1["kiln_lit_10"]:
                    events1["kiln_lit_10"] = True
                    s.aim((512066.5, 3.0, 512014.5), (512062.5, 5.5, 512019.0))
                    time.sleep(0.3)
                    s.photo("batch14-kiln-lit")
                    shutil.copy2(s.out / "batch14-kiln-lit.png", ARTIFACT_DIR / "batch14-kiln-lit.png")
                    print("  PASS S1 kiln lit with 10 rawbrick-fire", flush=True)
                set_speed(8)
            else:
                set_speed(0.5)
            time.sleep(0.5)
            return None

        res1 = wait(poll1, 900, "Scenario 1: bowl priority + 10 firebricks fired and stored")
        set_speed(0.5)
        assert events1["bowl_first"], "Bowl was not stored before firebricks!"
        assert events1["kiln_lit_10"], "Kiln was never observed lit with 10 rawbrick-fire!"
        assert res1["totals"]["burnedbrick-fire"] == 24, res1["totals"]
        assert res1["byChest"]["potterStore"].get("burnedbrick-fire", 0) == 10, res1["byChest"]
        s.aim((512067.0, 3.5, 512014.5), (512065.0, 5.5, 512019.0))
        time.sleep(0.3)
        s.photo("batch14-bricks-stored")
        shutil.copy2(s.out / "batch14-bricks-stored.png", ARTIFACT_DIR / "batch14-bricks-stored.png")
        print("PASS Scenario 1 complete (1 bowl first + 10 burnedbrick-fire stored, village total = 24)", flush=True)

        # Scenario 2: Full synthetic fire-clay pipeline.
        s.command("testsite batch14_synth_setup", "Site ready.")
        run_synth(s, began)

    print(f"PASS batch14_firebricks complete in {(time.monotonic()-began)/60:.2f} min", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2] if len(sys.argv) > 2 else "all")

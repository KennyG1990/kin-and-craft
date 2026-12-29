r"""Live trial for #718 & #720: Farmer depleted-soil refusal and Creative seed/hoe leak immunity.
- Phase 1 (#718): In warm May weather with only depleted zero-nutrient beds and an empty chest
  in Creative mode, Mira must report depleted soil (NOT weather) with zero items stored or planted.
- Phase 2 (#720): Adding 4 reachable fertile beds and 1 walled-off fertile bed next to the depleted bed,
  Mira must sow only the 4 reachable fertile beds, leave depleted and unreachable beds empty,
  and leave the supply chest completely empty (zero leaked Creative seeds/hoes) after returning.
- Phase 3 (Survival): Switching to Survival, clearing one crop, and stocking 4 seeds of that crop,
  Mira must replant that one bed and leave exactly 3 seeds in the chest.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch18_field_safety.py run/sim-v61-rc2/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Session, wait
from timber import arrive, join

ARTIFACT_DIR = ROOT / "run/live/batch18_proof"
FARMER_CODE = "kinandcraft:resident-mira"
BED = (512060, 3, 512022)
STAND = (512060.5, 3, 512023.5)
FERTILE = {f"{x},3,512016" for x in range(512064, 512068)}
DEPLETED = "512062,3,512016"
WALLED = "512070,3,512016"


def status(s):
    return json.loads(s.command("testsite batch18_status", "residents"))


def farmer(st):
    return next((r for r in st["residents"] if r["trade"] == "Farmer"), None)


def main(simulation):
    began = time.monotonic()
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time setmonth may", "")
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")
        s.command("testsite batch18_depleted", "Site ready.")

        s.api("teleport", dict(x=512062.5, y=4.0, z=512024.0))
        time.sleep(0.4)
        mira = arrive(s, FARMER_CODE, 512060.5, 512023.5)
        s.command("villagepact found Fieldvale", "Founded Fieldvale.")
        s.command("villagepact newcomer off", "Nobody new comes to Fieldvale.")
        join(s, mira, "farmer stay", "Farming", BED, stand=STAND)

        s.aim((512065.0, 3.0, 512016.0), (512061.0, 6.5, 512023.5))
        time.sleep(0.4)

        wait(lambda: "farming" in s.command("villagepact workplace", "").lower(), 30, "Mira to settle field")
        print("PASS field workplace settled", flush=True)

        # Phase 1 (#718): depleted soil refusal (must NOT blame weather).
        def phase1():
            st = status(s)
            m = farmer(st)
            msg = ((m.get("lacking") or "") + " " + (m.get("farmerProblem") or "")).strip()
            if msg:
                print(f"  [P1 {time.monotonic()-began:4.0f}s] Mira refusal: {msg} | chest={st['chest']} crops={st['crops']}", flush=True)
                if "too depleted" in msg.lower():
                    return st
            time.sleep(0.5)
            return None

        r1 = wait(phase1, 90, "Phase 1: depleted soil refusal in warm weather")
        m1 = farmer(r1)
        combined = ((m1.get("lacking") or "") + " " + (m1.get("farmerProblem") or "")).lower()
        assert "weather" not in combined, combined
        assert r1["chest"] == {}, r1["chest"]
        assert r1["crops"] == {}, r1["crops"]
        print("PASS Phase 1 (#718): accurate depleted-soil refusal, zero chest/crop change", flush=True)

        # Phase 2 (#720): mixed field (1 depleted + 4 reachable fertile + 1 walled fertile), empty chest in Creative.
        s.command("testsite batch18_mixed", "Site ready.")
        time.sleep(6.0)
        s.command("testsite batch18_wake", "Site ready.")
        def phase2():
            st = status(s)
            m = farmer(st)
            act = m.get("activity") or ""
            print(f"  [P2 {time.monotonic()-began:4.0f}s] job={m.get('job')} act={act} crops={len(st['crops'])} beds={st.get('beds')} chest={st['chest']} pack={m['pack']}", flush=True)
            assert DEPLETED not in st["crops"], st["crops"]
            assert WALLED not in st["crops"], st["crops"]
            if set(st["crops"].keys()) == FERTILE and m.get("job") == "done" and not m["pack"]:
                return st
            time.sleep(1.0)
            return None

        r2 = wait(phase2, 180, "Phase 2: sow 4 reachable fertile beds without leaking Creative items")
        time.sleep(15)
        r2_after = status(s)
        assert set(r2_after["crops"].keys()) == FERTILE, r2_after["crops"]
        assert DEPLETED not in r2_after["crops"] and WALLED not in r2_after["crops"], r2_after["crops"]
        assert r2_after["chest"] == {}, f"Creative items leaked into chest: {r2_after['chest']}"
        s.aim((512065.5, 3.0, 512016.0), (512061.5, 6.5, 512023.5))
        time.sleep(0.3)
        s.photo("batch18-field-safety")
        shutil.copy2(s.out / "batch18-field-safety.png", ARTIFACT_DIR / "batch18-field-safety.png")
        print("PASS Phase 2 (#720): 4 reachable fertile beds sown, depleted/walled empty, chest empty", flush=True)

        # Phase 3 (Survival): real seed accounting on replant (uses the crop kind that ripens in this world's climate).
        crop_path = r2_after["crops"]["512064,3,512016"]
        seed_code = "seeds-" + crop_path.split("-")[1]
        s.command("gamemode survival", "Game mode Survival set.")
        s.command("testsite batch18_survival_replant", "Site ready.")
        s.command("testsite batch18_wake", "Site ready.")

        def phase3():
            st = status(s)
            m = farmer(st)
            print(f"  [P3 {time.monotonic()-began:4.0f}s] job={m.get('job')} act={m.get('activity')} crops={len(st['crops'])} chest={st['chest']}", flush=True)
            if set(st["crops"].keys()) == FERTILE and m.get("job") == "done" and not m["pack"]:
                return st
            time.sleep(1.0)
            return None

        r3 = wait(phase3, 180, f"Phase 3: Survival replant 1 bed from {seed_code}:4")
        assert r3["chest"] == {seed_code: 3}, r3["chest"]
        print(f"PASS Phase 3 (Survival): replanted 1 bed, exactly {seed_code}:3 remaining", flush=True)

        s.healthy()
        s.stop()
    print(f"PASS batch18_field_safety complete in {(time.monotonic()-began)/60:.2f} min", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

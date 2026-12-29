"""Live VS Live Editor trial for Wave 17 (#303): smith prefers a full stack of copper bits over nuggets.

1. Phase 1 (Survival): yard has nugget-nativecopper:20 (slot 2) and metalbit-copper:20 (slot 15).
   Bera takes the 20 bits, leaves the 20 nuggets untouched, and finishes a copper hammer into store.
2. Phase 2 (Survival): yard is restocked with nugget-nativecopper:20 (slot 2) and metalbit-copper:19 (slot 15).
   Bera falls back to the 20 nuggets and leaves the 19 bits untouched.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch23_copper_bits.py run/sim-v61-rc2/engine
"""
from collections import Counter
import json
import re
import sys
import time

from editor import ROOT, Session, wait
from smith import LOOKS, PERSON as BERA, STANDS, STORES
from timber import beside, hire, resident
from trades import chest

YARD = (512075, 3, 512013)
STORE = STORES[0]


def counts(s, at):
    totals = Counter()
    for name, count in chest(s, at).values():
        totals[name] += count
    return dict(totals)


def slots_at(s, at):
    return chest(s, at)


def order_hammer(s, who):
    accepted = time.monotonic() + 720
    sped = False
    while True:
        person, now = resident(s, who)
        token = now.get("smithOrder", "")
        cmd = f"villagepact hammer {person} {token}".strip()
        try:
            beside(s, who)
            s.command(cmd, "Copper hammer ordered.")
            if sped:
                s.command("time calendarspeedmul 1", "")
            return
        except AssertionError as problem:
            text = str(problem)
            if "still burning" not in text and "still warm" not in text or time.monotonic() > accepted:
                raise
            if not sped:
                s.command("time calendarspeedmul 8", "")
                sped = True
            print("  Waiting for firepit/forge to cool:", text, flush=True)
            time.sleep(10)


def main(engine):
    trial = Session(engine, [ROOT / "Villagers", ROOT / "tests/live/Site"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Use a dedicated, idle VS Live copy with a fresh test world.")
    print(trial.world, flush=True)
    report = {"world": trial.world}
    with trial as s:
        s.command("gamemode survival", "")
        bera = hire(s, "smithy", BERA, "smith day", "Smithing", 12)
        wait(lambda: "(smithing)" in s.command("villagepact workplace", "").lower(), 20, "Bera to settle smithy")

        # Phase 1: 20 nuggets in slot 2, 20 bits in slot 15 -> must take bits first.
        print("=== PHASE 1: BITS PREFERRED OVER EARLIER NUGGETS ===", flush=True)
        s.command("testsite batch23_bits", "Site ready.")
        before1 = slots_at(s, YARD)
        assert before1.get(2) == ("nugget-nativecopper", 20), before1
        assert before1.get(15) == ("metalbit-copper", 20), before1
        print("YARD BEFORE P1:", before1, flush=True)

        s.command("time calendarspeedmul 1", "")
        order_hammer(s, bera)
        s.aim(LOOKS[0], STANDS[0])
        seen1 = []

        def gathered1():
            now = resident(s, bera)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen1 or seen1[-1] != step:
                print("  P1 Bera:", step, flush=True)
                seen1.append(step)
            assert step[1] != "blocked", (step, now.get("smithProblem"))
            act = step[0] or ""
            return step[2] == "gather completed" or any(k in act for k in ("Walking to the firepit", "Lighting firewood", "Smelting copper"))

        wait(gathered1, 180, "Bera to gather copper bits")
        after_gather1 = counts(s, YARD)
        print("YARD AFTER P1 GATHER:", after_gather1, flush=True)
        assert after_gather1.get("nugget-nativecopper", 0) == 20, after_gather1
        assert after_gather1.get("metalbit-copper", 0) == 0, after_gather1

        def done1():
            now = resident(s, bera)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen1 or seen1[-1] != step:
                if not seen1 or (seen1[-1][0] or "").split("\u00b7")[0] != (step[0] or "").split("\u00b7")[0]:
                    print("  P1 Bera:", step, flush=True)
                seen1.append(step)
            assert step[1] != "blocked", (step, now.get("smithProblem"))
            return step[1:] == ["done", "deposit completed"] and not now.get("unsettled")

        wait(done1, 480, "Bera to finish hammer from bits")
        yard_end1 = counts(s, YARD)
        store_end1 = counts(s, STORE)
        print(f"P1 END: yard={yard_end1} store={store_end1}", flush=True)
        assert store_end1.get("hammer-copper", 0) == 1, store_end1
        assert yard_end1.get("nugget-nativecopper", 0) == 20, yard_end1
        assert yard_end1.get("metalbit-copper", 0) == 0, yard_end1
        beside(s, bera)
        s.photo("batch23-bits-first")
        report["phase1"] = {"yardBefore": {str(k): list(v) for k, v in before1.items()}, "yardAfterGather": after_gather1, "yardEnd": yard_end1, "storeEnd": store_end1}
        print("PASS Phase 1 smith consumed 20 copper bits first and left 20 nuggets untouched", flush=True)

        # Phase 2: 20 nuggets in slot 2, 19 bits in slot 15 -> must fall back to nuggets.
        print("=== PHASE 2: 19 BITS FALLS BACK TO NUGGETS ===", flush=True)
        s.command("testsite batch23_fallback", "Site ready.")
        before2 = slots_at(s, YARD)
        assert before2.get(2) == ("nugget-nativecopper", 20), before2
        assert before2.get(15) == ("metalbit-copper", 19), before2
        print("YARD BEFORE P2:", before2, flush=True)

        order_hammer(s, bera)
        s.aim(LOOKS[0], STANDS[0])
        seen2 = []

        def gathered2():
            now = resident(s, bera)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen2 or seen2[-1] != step:
                print("  P2 Bera:", step, flush=True)
                seen2.append(step)
            assert step[1] != "blocked", (step, now.get("smithProblem"))
            act = step[0] or ""
            return step[2] == "gather completed" or any(k in act for k in ("Walking to the firepit", "Lighting firewood", "Smelting copper"))

        wait(gathered2, 180, "Bera to gather fallback copper nuggets")
        after_gather2 = counts(s, YARD)
        print("YARD AFTER P2 GATHER:", after_gather2, flush=True)
        assert after_gather2.get("nugget-nativecopper", 0) == 0, after_gather2
        assert after_gather2.get("metalbit-copper", 0) == 19, after_gather2
        beside(s, bera)
        s.photo("batch23-nugget-fallback")
        report["phase2"] = {"yardBefore": {str(k): list(v) for k, v in before2.items()}, "yardAfterGather": after_gather2}
        print("PASS Phase 2 smith fell back to 20 nuggets and left 19 copper bits untouched", flush=True)

        s.healthy()
        s.stop()

        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad_lines = [ln for ln in log_text.splitlines() if re.search(r"\[(Error|Fatal)\]", ln)]
        mod_warnings = [ln for ln in log_text.splitlines() if "[Warning]" in ln and ("kinandcraft" in ln.lower() or "villager" in ln.lower() or "tradeplaces" in ln.lower())]
        print(f"LOG ERRORS={len(bad_lines)} MOD_WARNINGS={len(mod_warnings)}", flush=True)
        report["logErrors"] = len(bad_lines)
        report["modWarnings"] = len(mod_warnings)
        (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        assert len(bad_lines) == 0 and len(mod_warnings) == 0, (bad_lines[:5], mod_warnings[:5])
        print("PASS report written to", s.out / "report.json", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(sys.argv[1])

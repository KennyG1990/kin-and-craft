"""Live VS Live Editor trial for Wave 14 (#831): Creative-mode order aborts must not leak virtual tools/inputs into real chests.

1. Creative Arborist abort at collect (4 real pine logs on ground): tools chest stays at 1 axe (not 2!), 0 ground drops, 4 logs stored.
2. Creative Potter abort at form (clayform placed on bench): bench clears to air, real supply chest blue clay count stays unchanged.

    python -B tests/live/batch22_creative_abort.py run/sim-v61-rc2/engine
"""
from collections import Counter
import json
import re
import sys

from editor import ROOT, Session, wait
from timber import PERSON as IVO, STORE, TOOLS, TREE, beside, hire, resident
from trades import SUPPLY, chest

POTTER = "kinandcraft:resident-tala"


def counts(s, at):
    totals = Counter()
    for name, count in chest(s, at).values():
        totals[name] += count
    return dict(totals)


def drops_at(s, at, radius=16, prefix=""):
    reply = s.command(f"testsite batch21_drops:{at[0]},{at[1]},{at[2]},{radius},{prefix}", "Batch21Drops ")
    return json.loads(reply.split("Batch21Drops ", 1)[1].strip())


def block_at(s, x, y, z):
    return s.command(f"testsite batch21_block:{x},{y},{z}", "Batch21Block ").split("Batch21Block ", 1)[1].strip()


def wait_armed(s, seconds, what):
    def fired():
        data = json.loads(s.command("testsite batch21_armed", "Batch21Armed ").split("Batch21Armed ", 1)[1].strip())
        return data if data.get("fired") else False
    return wait(fired, seconds, what)


def phase_arborist_creative(s):
    print("=== PHASE 1: CREATIVE ARBORIST ABORT (NO VIRTUAL AXE LEAK) ===", flush=True)
    ivo = hire(s, "build", IVO, "arborist", "Forestry", 12)
    wait(lambda: "(forestry)" in s.command("villagepact workplace", "").lower(), 20, "Ivo to settle wood store")
    before_tools = counts(s, TOOLS)
    assert before_tools.get("axe-felling-copper", 0) == 1, before_tools
    s.command("time calendarspeedmul 1", "")
    s.command(f"testsite batch21_arm:{IVO},collect", "Batch21ArmedWait ok")
    beside(s, ivo)
    s.command(f"villagepact timber {ivo[1]}", "Timber harvest ordered.")

    aborted = wait_armed(s, 90, "Ivo to fell tree and abort at collect")
    print("ARBORIST ABORTED:", aborted, flush=True)
    assert aborted["stage"] == "collect" and aborted["total"] >= 4, aborted
    assert "Agreement ended" in aborted["reply"], aborted

    wait(lambda: resident(s, ivo)[1].get("job") == "done" and
         resident(s, ivo)[1].get("result") == "order returned",
         120, "Ivo to recover ground logs and discard virtual axe")

    left_drops = drops_at(s, TREE, 18, "log-placed-")
    store_now = counts(s, STORE)
    tools_now = counts(s, TOOLS)
    print(f"ARBORIST AFTER: leftDrops={left_drops} store={store_now} tools={tools_now}", flush=True)
    assert left_drops["total"] == 0, left_drops
    assert store_now.get("log-placed-pine-ud", 0) >= aborted["total"], (aborted, store_now)
    assert tools_now.get("axe-felling-copper", 0) == 1, (before_tools, tools_now)
    beside(s, ivo)
    s.photo("batch22-creative-arborist")
    print("PASS Phase 1 Creative Arborist abort kept real chest at 1 axe", flush=True)


def phase_potter_creative(s):
    print("=== PHASE 2: CREATIVE POTTER ABORT (NO VIRTUAL CLAY LEAK) ===", flush=True)
    s.command("testsite batch21_reset", "Site ready.")
    tala = hire(s, "potter", POTTER, "potter day", "Pottery", 8)
    wait(lambda: "(pottery)" in s.command("villagepact workplace", "").lower(), 20, "Tala to settle pottery")
    before_supply = counts(s, SUPPLY)
    before_clay = before_supply.get("clay-blue", 0)
    s.command("time calendarspeedmul 1", "")
    s.command(f"testsite batch21_arm:{POTTER},form", "Batch21ArmedWait ok")
    beside(s, tala)
    s.command(f"villagepact potter {tala[1]}", "Pottery ordered.")

    aborted = wait_armed(s, 90, "Tala to place clayform and abort at form")
    print("POTTER ABORTED:", aborted, flush=True)
    assert aborted["stage"] == "form" and "Agreement ended" in aborted["reply"], aborted

    wait(lambda: resident(s, tala)[1].get("job") == "done" and
         resident(s, tala)[1].get("result") == "order returned",
         120, "Tala to clear bench and discard virtual clay")

    bench = block_at(s, aborted["benchX"], aborted["benchY"], aborted["benchZ"])
    after_supply = counts(s, SUPPLY)
    print(f"POTTER AFTER: bench={bench} beforeClay={before_clay} afterSupply={after_supply}", flush=True)
    assert bench == "game:air", bench
    assert after_supply.get("clay-blue", 0) == before_clay, (before_clay, after_supply)
    beside(s, tala)
    s.photo("batch22-creative-potter")
    print("PASS Phase 2 Creative Potter abort kept real clay unchanged", flush=True)


def main(engine):
    trial = Session(engine, [ROOT / "Villagers", ROOT / "tests/live/Site"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Use a dedicated, idle VS Live copy with a fresh test world.")
    print(trial.world, flush=True)
    with trial as s:
        s.command("gamemode creative", "")
        phase_arborist_creative(s)
        phase_potter_creative(s)
        s.healthy()
        s.stop()

        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad_lines = [ln for ln in log_text.splitlines() if re.search(r"\[(Error|Fatal)\]", ln)]
        mod_warnings = [ln for ln in log_text.splitlines() if "[Warning]" in ln and ("kinandcraft" in ln.lower() or "villager" in ln.lower() or "station" in ln.lower())]
        print(f"LOG ERRORS={len(bad_lines)} MOD_WARNINGS={len(mod_warnings)}", flush=True)
        if bad_lines:
            print("\n".join(bad_lines[:10]), flush=True)
        if mod_warnings:
            print("\n".join(mod_warnings[:10]), flush=True)
        assert len(bad_lines) == 0, bad_lines
        assert len(mod_warnings) == 0, mod_warnings

    print("PASS", trial.world, flush=True)


if __name__ == "__main__":
    main(sys.argv[1])

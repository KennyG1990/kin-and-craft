"""Live VS Live Editor trial for Wave 13 (#157): Ground-drop & multi-trade abort recovery.

Tests three trades inside a single disposable VS Live world using a deterministic 20ms server-tick abort trigger:
1. Arborist: abort at stage=collect while pine logs lie on the ground -> recovers logs & returns axe, 0 ground drops left.
2. Potter: abort at stage=form once clayform sits on bench -> removes clayform & conserves all blue clay.
3. Glassmaker: abort at stage=collect while glass & firebricks lie on the ground -> recovers both & returns tools, 0 ground drops left.

    python -B tests/live/batch21_abort_recovery.py run/sim-v61-rc2/engine
"""
from collections import Counter
import json
import re
import sys

from editor import ROOT, Session, wait
from timber import PERSON as IVO, STORE, TOOLS, TREE, beside, hire, resident
from trades import SHELF, SUPPLY, chest

POTTER = "kinandcraft:resident-tala"
GLASS = "kinandcraft:resident-enno"
STATION = (512074, 3, 512014)


def counts(s, at):
    totals = Counter()
    for name, count in chest(s, at).values():
        totals[name] += count
    return dict(totals)


def drops_at(s, at, radius=14, prefix=""):
    cmd = f"testsite batch21_drops:{at[0]},{at[1]},{at[2]},{radius},{prefix}"
    reply = s.command(cmd, "Batch21Drops ")
    return json.loads(reply.split("Batch21Drops ", 1)[1].strip())


def block_at(s, x, y, z):
    reply = s.command(f"testsite batch21_block:{x},{y},{z}", "Batch21Block ")
    return reply.split("Batch21Block ", 1)[1].strip()


def arm_abort(s, code, stage):
    s.command(f"testsite batch21_arm:{code},{stage}", "Batch21ArmedWait ok")


def wait_armed(s, seconds, what):
    def fired():
        reply = s.command("testsite batch21_armed", "Batch21Armed ")
        data = json.loads(reply.split("Batch21Armed ", 1)[1].strip())
        return data if data.get("fired") else False
    return wait(fired, seconds, what)


def phase_arborist(s):
    print("=== PHASE 1: ARBORIST GROUND-DROP ABORT ===", flush=True)
    ivo = hire(s, "build", IVO, "arborist", "Forestry", 12)
    wait(lambda: "(forestry)" in s.command("villagepact workplace", "").lower(), 20, "Ivo to settle wood store")
    person = ivo[1]
    before_tools = counts(s, TOOLS)
    s.command("time calendarspeedmul 1", "")
    arm_abort(s, IVO, "collect")
    beside(s, ivo)
    s.command(f"villagepact timber {person}", "Timber harvest ordered.")

    aborted = wait_armed(s, 90, "Ivo to fell tree and trigger deterministic abort at collect")
    print(f"ARBORIST ABORTED: {aborted}", flush=True)
    assert aborted["stage"] == "collect" and aborted["total"] >= 4, aborted
    assert "Agreement ended" in aborted["reply"], aborted

    wait(lambda: resident(s, ivo)[1].get("job") == "done" and
         resident(s, ivo)[1].get("result") == "order returned",
         120, "Ivo to recover ground logs and return axe")

    left_drops = drops_at(s, TREE, 18, "log-placed-")
    store_now = counts(s, STORE)
    tools_now = counts(s, TOOLS)
    print(f"ARBORIST AFTER: leftDrops={left_drops} store={store_now} tools={tools_now}", flush=True)
    assert left_drops["total"] == 0, left_drops
    assert any(k.startswith("log-placed-") and v >= aborted["total"] for k, v in store_now.items()), (aborted, store_now)
    assert tools_now.get("axe-felling-copper", 0) == before_tools.get("axe-felling-copper", 0), (before_tools, tools_now)
    beside(s, ivo)
    s.photo("batch21-arborist-recovered")
    print("PASS Phase 1 Arborist ground-drop abort recovery", flush=True)


def phase_potter(s):
    print("=== PHASE 2: POTTER CLAYFORM ABORT ===", flush=True)
    s.command("testsite batch21_reset", "Site ready.")
    tala = hire(s, "potter", POTTER, "potter day", "Pottery", 8)
    wait(lambda: "(pottery)" in s.command("villagepact workplace", "").lower(), 20, "Tala to settle pottery")
    person = tala[1]
    before_supply = counts(s, SUPPLY)
    before_clay = before_supply.get("clay-blue", 0)
    assert before_clay > 0, before_supply
    s.command("time calendarspeedmul 1", "")
    arm_abort(s, POTTER, "form")
    beside(s, tala)
    s.command(f"villagepact potter {person}", "Pottery ordered.")

    aborted = wait_armed(s, 90, "Tala to place clayform and trigger deterministic abort at form")
    print(f"POTTER ABORTED: {aborted}", flush=True)
    assert aborted["stage"] == "form" and "Agreement ended" in aborted["reply"], aborted

    wait(lambda: resident(s, tala)[1].get("job") == "done" and
         resident(s, tala)[1].get("result") == "order returned",
         120, "Tala to clear bench and return clay")

    bench = block_at(s, aborted["benchX"], aborted["benchY"], aborted["benchZ"])
    after_supply = counts(s, SUPPLY)
    print(f"POTTER AFTER: bench={bench} beforeClay={before_clay} afterSupply={after_supply}", flush=True)
    assert bench == "game:air", bench
    assert after_supply.get("clay-blue", 0) == before_clay, (before_clay, after_supply)
    beside(s, tala)
    s.photo("batch21-potter-recovered")
    print("PASS Phase 2 Potter clayform abort recovery", flush=True)


def phase_glass(s):
    print("=== PHASE 3: GLASSMAKER BROKEN-BLOOMERY GROUND-DROP ABORT ===", flush=True)
    s.command("testsite batch21_reset", "Site ready.")
    enno = hire(s, "glass", GLASS, "glass day", "Glassmaking", 8)
    wait(lambda: "(glassmaking)" in s.command("villagepact workplace", "").lower(), 20, "Enno to settle glassworks")
    person = enno[1]
    before_supply = counts(s, SUPPLY)
    s.command("time calendarspeedmul 1", "")
    arm_abort(s, GLASS, "collect")
    beside(s, enno)
    s.command(f"villagepact glass {person}", "Glassmaking ordered.")

    wait(lambda: "h left" in (resident(s, enno)[1].get("activity") or "").lower(),
         120, "Enno to load and light the bloomery")
    print("GLASS: bloomery lit, fast-forwarding burn...", flush=True)
    s.command("time calendarspeedmul 8", "")

    aborted = wait_armed(s, 300, "Enno to break bloomery and trigger deterministic abort at collect")
    s.command("time calendarspeedmul 1", "")
    print(f"GLASS ABORTED: {aborted}", flush=True)
    assert aborted["stage"] == "collect" and aborted["items"].get("glass-plain", 0) >= 2, aborted
    assert aborted["items"].get("burnedbrick-fire", 0) >= 1, aborted
    assert "Agreement ended" in aborted["reply"], aborted

    wait(lambda: resident(s, enno)[1].get("job") == "done" and
         resident(s, enno)[1].get("result") == "order returned",
         120, "Enno to recover ground glass/bricks and return tools")

    left_glass = drops_at(s, STATION, 12, "glass-plain")
    left_brick = drops_at(s, STATION, 12, "burnedbrick-fire")
    store_now = counts(s, SHELF)
    supply_now = counts(s, SUPPLY)
    total_glass = store_now.get("glass-plain", 0) + supply_now.get("glass-plain", 0)
    total_bricks = store_now.get("burnedbrick-fire", 0) + supply_now.get("burnedbrick-fire", 0)
    print(f"GLASS AFTER: leftGlass={left_glass} leftBrick={left_brick} store={store_now} supply={supply_now}", flush=True)
    assert left_glass["total"] == 0, left_glass
    assert left_brick["total"] == 0, left_brick
    assert total_glass == aborted["items"]["glass-plain"], (aborted, total_glass)
    assert total_bricks >= aborted["items"]["burnedbrick-fire"], (aborted, total_bricks)
    assert supply_now.get("pickaxe-copper", 0) == before_supply.get("pickaxe-copper", 1), supply_now
    assert supply_now.get("firestarter", 0) == before_supply.get("firestarter", 1), supply_now
    beside(s, enno)
    s.photo("batch21-glass-recovered")
    print("PASS Phase 3 Glassmaker ground-drop abort recovery", flush=True)


def main(engine):
    trial = Session(engine, [ROOT / "Villagers", ROOT / "tests/live/Site"])
    if trial.desk or trial.out.exists() or not trial.world.startswith("vs-live-test-"):
        raise RuntimeError("Use a dedicated, idle VS Live copy with a fresh test world.")
    print(trial.world, flush=True)
    with trial as s:
        s.command("gamemode survival", "")
        phase_arborist(s)
        phase_potter(s)
        phase_glass(s)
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

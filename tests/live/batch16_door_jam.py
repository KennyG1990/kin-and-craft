r"""Live trial for Batch 16 Doorway StepBack Span, 2x3 Gate, and Cliff-Edge Safety (#670):
- Single shut oak door: two villagers placed side by side against the shut north face cross south cleanly
- 2-wide shut 2x3 oak gate: two villagers placed against separate gate leaves cross north cleanly
- Elevated 1-block-wide cliff bridge with shut oak door: verifies DoorSpan.StepBackTarget center fallback
  and that both villagers cross south without falling off the 3-block drops

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch16_door_jam.py run/sim-v61-rc2/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import arrive, join
from trades import TRADES

ARTIFACT_DIR = ROOT / "run/live/batch16_proof"
BED1 = (512054, 3, 512026)
BED2 = (512056, 3, 512026)
STAND1 = (512054.5, 3, 512024.5)
STAND2 = (512056.5, 3, 512024.5)


def wait_cross(s, label, done_fn, timeout=25, min_y_floor=None):
    samples = []
    t0 = time.monotonic()

    def poll():
        st = json.loads(s.command("testsite batch16_jam_status", "minY"))
        samples.append(st)
        r1, r2 = st["r1"], st["r2"]
        assert r1["alive"] and r2["alive"], f"{label}: villager died: {st}"
        if min_y_floor is not None:
            assert st["minY"] >= min_y_floor, f"{label}: villager fell off bridge! {st}"
        if done_fn(r1, r2):
            return st
        time.sleep(0.25)
        return None

    final = wait(poll, timeout, label)
    elapsed = round(time.monotonic() - t0, 2)
    print(f"  PASS {label} in {elapsed}s: {final}", flush=True)
    return {"elapsed_s": elapsed, "final": final, "samples": len(samples)}


def main(simulation):
    began = time.monotonic()
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.2", "")
        s.command("testsite batch16_door_setup", "Site ready.")

        s.api("teleport", dict(x=512055.5, y=4.0, z=512024.5))
        time.sleep(0.4)
        v1 = arrive(s, TRADES["arborist"][0], 512054.5, 512023.5)
        s.command("villagepact found Jamvale", "Founded Jamvale.")
        s.command("villagepact newcomer off", "Nobody new comes to Jamvale.")
        s.command("villagepact keep 0", "The village keeps")
        join(s, v1, "arborist stay", "Forestry", BED1, stand=STAND1)

        v2 = arrive(s, TRADES["cook"][0], 512056.5, 512023.5)
        join(s, v2, "cook stay", "Cooking", BED2, stand=STAND2)

        s.command("gamemode spectator", "")
        s.aim((512064.5, 4.0, 512019.5), (512064.5, 9.0, 512027.0))
        time.sleep(0.4)

        # Scenario 1: Single shut oak door (cross south to z >= 512020.0)
        single_start = json.loads(s.command("testsite batch16_jam_single", "doorOpenedBefore"))
        assert single_start["doorOpenedBefore"] is False, single_start
        single_res = wait_cross(
            s,
            "single shut door crossing (#670)",
            lambda r1, r2: r1["z"] >= 512020.0 and r2["z"] >= 512020.0,
        )
        s.aim((512064.5, 4.0, 512019.5), (512061.5, 6.0, 512015.0))
        time.sleep(0.3)
        s.photo("batch16-door-single")
        shutil.copy2(s.out / "batch16-door-single.png", ARTIFACT_DIR / "batch16-door-single.png")

        # Scenario 2: 2-wide shut 2x3 oak gate (cross north to z <= 512015.0)
        gate_start = json.loads(s.command("testsite batch16_jam_gate", "doorOpenedBefore"))
        assert gate_start["doorOpenedBefore"] is False, gate_start
        gate_res = wait_cross(
            s,
            "2-wide shut 2x3 gate crossing (#670)",
            lambda r1, r2: r1["z"] <= 512015.0 and r2["z"] <= 512015.0,
        )
        s.aim((512064.5, 4.5, 512016.0), (512060.5, 6.5, 512020.0))
        time.sleep(0.3)
        s.photo("batch16-door-gate")
        shutil.copy2(s.out / "batch16-door-gate.png", ARTIFACT_DIR / "batch16-door-gate.png")

        # Scenario 3: Narrow 1-wide cliff bridge + StepBackTarget center fallback
        bridge_start = json.loads(s.command("testsite batch16_jam_bridge", "doorOpenedBefore"))
        assert bridge_start["doorOpenedBefore"] is False, bridge_start
        probe = bridge_start["extra"]
        print("  #670 bridge StepBackTarget probe:", probe, flush=True)
        assert probe["straightOk"] is True and probe["probeCenterFallbackOk"] is True, bridge_start
        bridge_res = wait_cross(
            s,
            "narrow cliff bridge shut door crossing (#670)",
            lambda r1, r2: r1["z"] >= 512020.0 and r2["z"] >= 512020.0,
            min_y_floor=5.5,
        )
        s.aim((512080.5, 7.0, 512019.5), (512075.5, 9.5, 512014.5))
        time.sleep(0.3)
        s.photo("batch16-door-bridge")
        shutil.copy2(s.out / "batch16-door-bridge.png", ARTIFACT_DIR / "batch16-door-bridge.png")

        log_text = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
        bad_lines = [
            line for line in log_text.splitlines()
            if any(tok in line for tok in ("[Error]", "[Fatal]", "Village doorway", "occupied by", "Door unavailable"))
        ]
        assert not bad_lines, f"Unexpected doorway/server errors: {bad_lines}"

        s.healthy()
        s.stop()

    report = {
        "editor": s.facts,
        "world": s.world,
        "minutes": round((time.monotonic() - began) / 60, 2),
        "single": {"start": single_start, "result": single_res},
        "gate": {"start": gate_start, "result": gate_res},
        "bridge": {"start": bridge_start, "result": bridge_res},
    }
    (s.out / "report_batch16_door_jam.json").write_text(json.dumps(report, indent=2), "utf-8")
    print("PASS Batch 16 door-jam fixes verified live in", report["minutes"], "min", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]).resolve())
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

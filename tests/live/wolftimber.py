"""Live trial (#448): wood cutter waits inside the village while nearby trees are temporarily shunned by a wolf.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/wolftimber.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import PERSON, beside, entity, hire, logs, resident

NEAR_TREE = (512064, 3, 512008)
FAR_TREE = (512064, 3, 511955)
WOLF = "game:wolf-eurasian-adult-male"


def tree_standing(s, pos):
    return s.api(f"block?x={pos[0]}&y={pos[1]}&z={pos[2]}")["server"]["block"] == "game:log-grown-pine-ud"


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "wolftimber", PERSON, "arborist stay", "Forestry", keep=0)
        s.api("entity/spawn", dict(code=WOLF, x=512064.5, y=3.1, z=512001.5))
        time.sleep(1.0)
        s.command("villagepact keep 4", "The village keeps")

        seen = []
        saw_wait_nearby = False
        start = time.monotonic()
        min_z = 999999.0
        while time.monotonic() - start < 30.0:
            at = entity(s, PERSON)
            now = resident(s, PERSON)[1]
            min_z = min(min_z, at["z"])
            step = [now.get(k) for k in ("activity", "job", "result", "lacking")]
            if not seen or seen[-1] != step:
                seen.append(step)
                print("  Ivo (wolf present):", step, f"z={at['z']:.1f}", flush=True)
            if "not safe by the trees" in (now.get("lacking") or ""):
                saw_wait_nearby = True
            assert at["z"] > 511990, f"Ivo left the village toward the far tree: z={at['z']}"
            assert tree_standing(s, NEAR_TREE), "Nearby tree was felled while wolf guarded it"
            assert tree_standing(s, FAR_TREE), "Distant tree was felled while nearby tree was shunned"
            assert step[1] != "blocked", (step, now.get("arboristProblem"))
            time.sleep(1.0)

        s.aim((NEAR_TREE[0] + .5, NEAR_TREE[1] + 1.5, NEAR_TREE[2] + .5), (NEAR_TREE[0] + 4.5, NEAR_TREE[1] + 2.5, NEAR_TREE[2] + 6.5))
        s.photo("wolftimber-waiting")
        print(f"PASS Ivo stayed inside village (min z={min_z:.1f}, saw_wait_nearby={saw_wait_nearby}) and both trees stand while wolf guards nearby tree", flush=True)

        s.command("testsite calmwolves", "Site ready.")

        def done():
            now = resident(s, PERSON)[1]
            step = [now.get(k) for k in ("activity", "job", "result", "lacking")]
            if not seen or seen[-1] != step:
                seen.append(step)
                print("  Ivo (wolf gone):", step, flush=True)
            assert step[1] != "blocked", (step, now.get("arboristProblem"))
            return not tree_standing(s, NEAR_TREE) and logs(s) == 4

        wait(done, 180, "Ivo to fell the nearby tree and store 4 logs after wolf removed")
        assert tree_standing(s, FAR_TREE), "Distant tree should still stand"
        beside(s, PERSON)
        s.photo("wolftimber-done")
        print("PASS nearby tree felled and 4 logs stored while distant tree remains standing", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(
        json.dumps(dict(editor=s.facts, world=s.world, min_z=min_z, saw_wait_nearby=saw_wait_nearby, logs=4), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

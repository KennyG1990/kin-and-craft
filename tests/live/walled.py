"""Live trial (#292): ten walled-in villagers back off up to 15s keeping server step cost < 1 ms, and wake within 1s when a block is removed.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/walled.py run/local-gemini/engine
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import arrive, join

CODES = [
    ("kinandcraft:resident-ivo", "arborist stay", "Forestry"),
    ("kinandcraft:resident-frida", "arborist stay", "Forestry"),
    ("kinandcraft:resident-pia", "cook stay", "Cooking"),
    ("kinandcraft:resident-bram", "cook stay", "Cooking"),
    ("kinandcraft:resident-thea", "builder stay", "Building"),
    ("kinandcraft:resident-arne", "builder stay", "Building"),
    ("kinandcraft:resident-otto", "baker stay", "Baking"),
    ("kinandcraft:resident-greta", "baker stay", "Baking"),
    ("kinandcraft:resident-hilda", "breeder stay", "Looking after animals"),
    ("kinandcraft:resident-olaf", "breeder stay", "Looking after animals"),
]


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512060.0, 3.5, 512018.0), (512056.0, 3.0, 512020.0))
        s.command("testsite walled", "Site ready.")

        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")

        for i, (code, duty, agreed) in enumerate(CODES):
            who = arrive(s, code, x=512046.5 + i * 2, z=512006.5)
            join(s, who, duty, agreed, (512046 + i * 2, 3, 512008), stand=(512046.5 + i * 2, 3, 512010.5))

        s.command("testsite walled_trap", "Trapped 10")
        s.aim((512052.0, 3.5, 512028.0), (512052.0, 18.0, 512046.0))
        s.photo("walled-trapped")

        # Run 38s bench so all 10 trapped residents walk through 5s -> 8s -> 12s -> 15s backoff tiers.
        s.command("testsite walled_bench", "Bench started.")
        wait(lambda: not json.loads(s.command("testsite walled_bench_read", "meanMs"))["running"], 60, "38s walled bench to finish")
        bench = json.loads(s.command("testsite walled_bench_read", "meanMs"))
        print("  Walled bench:", bench, flush=True)
        assert bench["ticks"] >= 100 and bench["meanMs"] < 1.0 and bench["maxPause"] >= 10.0 and bench["minFailures"] >= 3, bench

        # Break 1 doorway per pen and confirm fast wake via ChunkDirty within < 1000ms.
        s.command("testsite walled_break", "Opened 10 pens.")
        def all_woke():
            st = json.loads(s.command("testsite walled_status", "maxWakeMs"))
            return st if st["woke"] == 10 else None
        st = wait(all_woke, 15, "all 10 villagers to wake after block removal")
        time.sleep(2.5)
        st = json.loads(s.command("testsite walled_status", "maxWakeMs"))
        print("  Wake status:", st, flush=True)
        assert st["woke"] == 10 and 0 <= st["maxWakeMs"] < 1000 and st["escaped"] >= 5, st

        s.photo("walled-freed")
        print(f"PASS 10 walled-in villagers averaged {bench['meanMs']:.4f} ms/step (maxPause={bench['maxPause']}s) and woke within {st['maxWakeMs']} ms", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, bench=bench, wake=st), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

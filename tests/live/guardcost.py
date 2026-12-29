"""Live trial (#446): measure 4 guards chasing moving and unreachable targets across the village (baseline vs scaled).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/guardcost.py run/local-gemini/engine [tag]
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import arrive

GUARDS = [
    "kinandcraft:resident-halvar",
    "kinandcraft:resident-sigrun",
    "kinandcraft:resident-halvar",
    "kinandcraft:resident-sigrun",
]


def hire_guard(s, code, x, bed, stand):
    s.choose(bed, stand, "villagepact bed", "Selected bed")
    _, person = arrive(s, code, x=x, z=bed[2] - 1.5)
    ents = [e for e in s.api("entities?code=" + code)["server"] if e["id"] == person]
    if ents:
        s.api("teleport", {"x": ents[0]["x"], "y": ents[0]["y"], "z": ents[0]["z"]})
        time.sleep(0.3)
    ticket = re.search(r"[0-9a-f]{32}", s.command(f"villagepact offer {person} guard stay", "Considering"))[0]

    def answered():
        replies = s.api("command", {"text": "/villagepact review " + ticket, "wait_ms": 750})["replies"]
        text = " ".join(r["text"] for r in replies)
        assert not text or "Decision pending" in text or "Keeping watch in exchange for lodging." in text, text
        return "Keeping watch" in text

    wait(answered, 30, "an answer to the guard offer")
    before = s.command("villagepact roster", "Trial")
    s.command("villagepact confirm " + ticket, "Joined Trial.")
    wait(lambda: s.command("villagepact roster", "Trial") != before, 15, "guard in the village roster")
    return person


def run_arm(s, mode, duration_s, bench_cmd):
    spawn_cmd = "guardcost_spawn_reachable" if mode == "reachable" else "guardcost_spawn_unreachable"
    s.command(f"testsite {spawn_cmd}", "Foe ")
    s.command(f"testsite {bench_cmd}", "Guard bench started.")
    t0 = time.monotonic()
    while time.monotonic() - t0 < duration_s:
        time.sleep(1.0)
        s.command("testsite guardcost_step", "Stepped")
    wait(lambda: not json.loads(s.command("testsite guardcost_bench_read", "guardMeanMs"))["running"], 15, f"{mode} bench stop")
    return json.loads(s.command("testsite guardcost_bench_read", "guardMeanMs"))


def main(simulation, tag="run"):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512060.0, 3.5, 512018.0), (512060.0, 3.0, 512018.0))
        s.command("testsite guardcost", "Site ready.")

        s.command("villagepact found Trial", "Founded Trial.")
        s.command("villagepact newcomer off", "Nobody new comes to Trial.")
        s.command("villagepact keep 0", "The village keeps")

        for i, code in enumerate(GUARDS):
            hire_guard(s, code, 512054.5 + i * 2, (512054 + i * 2, 3, 512023), (512054.5 + i * 2, 3, 512025.5))

        s.aim((512060.0, 3.5, 511995.0), (512060.0, 14.0, 512032.0))
        reach = run_arm(s, "reachable", 12.0, "guardcost_bench_12")
        unreach = run_arm(s, "unreachable", 10.0, "guardcost_bench_10")
        print(f"  [{tag}] reachable:", reach, flush=True)
        print(f"  [{tag}] unreachable:", unreach, flush=True)
        assert reach["ticks"] >= 80 and reach["guardMeanMs"] < 5.0, reach
        assert unreach["ticks"] >= 60 and unreach["guardMeanMs"] < 5.0, unreach

        s.photo(f"guardcost-{tag}")
        print(f"PASS [{tag}] reachable={reach['guardMeanMs']:.4f} ms/step ({reach['replans']} replans), unreachable={unreach['guardMeanMs']:.4f} ms/step ({unreach['replans']} replans)", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(tag=tag, editor=s.facts, world=s.world, reachable=reach, unreachable=unreach), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe [and optional tag].")
    try:
        main(Path(sys.argv[1]), sys.argv[2] if len(sys.argv) == 3 else "run")
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

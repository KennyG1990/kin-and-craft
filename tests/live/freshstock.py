"""Live trial (#607): short/worn flax coils do not count as fresh stock, while fresh coils do satisfy keep=3.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/freshstock.py run/local-gemini/engine
"""
import json
from pathlib import Path
import shutil
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import BED, STAND, TOOLS, arrive, beside, join, resident

TALA = "kinandcraft:resident-tala"


def chest_counts(s, pos=TOOLS):
    slots = s.api(f"block?x={pos[0]}&y={pos[1]}&z={pos[2]}")["server"]["inventory"]["slots"]
    coils = sum(slot["count"] for slot in slots if slot["code"] == "villagetestropes:coil-flax")
    twine = sum(slot["count"] for slot in slots if slot["code"] == "game:flaxtwine")
    return coils, twine


def main(simulation):
    session = Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"])
    guest = session.out / "data/Mods/villagetestropes"
    if guest.exists():
        shutil.rmtree(guest, ignore_errors=True)
    shutil.copytree(ROOT / "tests/live/Ropes", guest)
    wrong = guest / "assets/villagetestropes/config/villagertrades/wrong.json"
    if wrong.exists():
        wrong.unlink()
    try:
        with session as s:
            s.command("time set 12", "")
            s.command("time calendarspeedmul 0.1", "")
            s.aim((TOOLS[0] + .5, TOOLS[1] + 1, TOOLS[2] + .5), STAND)
            s.command("testsite freshcoil", "Site ready.")
            who = arrive(s, TALA)
            s.command("testsite ropemaker", "Site ready.")
            s.command("villagepact found Trial", "Founded Trial.")
            s.command("villagepact newcomer off", "Nobody new comes to Trial.")
            join(s, who, "ropemaker stay", "Making rope", BED)

            coils0, twine0 = chest_counts(s)
            print(f"  Start chest: coil-flax={coils0}, flaxtwine={twine0}", flush=True)
            assert coils0 == 3 and twine0 == 12, (coils0, twine0)

            seen = []

            def finished():
                now = resident(s, who)[1]
                step = [now.get(k) for k in ("activity", "job", "result")]
                if not seen or seen[-1] != step:
                    seen.append(step)
                    print("  Tala:", step, flush=True)
                coils, twine = chest_counts(s)
                return coils == 6 and twine == 0

            wait(finished, 240, "Tala to craft 3 fresh flax coils and consume all 12 flax twine")
            coils1, twine1 = chest_counts(s)
            assert coils1 == 6 and twine1 == 0, (coils1, twine1)
            print(f"PASS Part 1: 3 short coils ignored -> chest now has coil-flax={coils1}, flaxtwine={twine1}", flush=True)

            s.command("testsite moretwine", "Site ready.")
            coils2, twine2 = chest_counts(s)
            assert coils2 == 6 and twine2 == 4, (coils2, twine2)
            start = time.monotonic()
            while time.monotonic() - start < 25.0:
                coils_now, twine_now = chest_counts(s)
                assert coils_now == 6 and twine_now == 4, f"Expected no 4th coil crafted: coils={coils_now}, twine={twine_now}"
                time.sleep(1.0)
            print(f"PASS Part 2: 3 fresh coils satisfy keep=3 -> chest stayed coil-flax=6, flaxtwine=4", flush=True)

            beside(s, who)
            s.photo("freshstock-done")
            s.healthy()
            s.stop()
    finally:
        shutil.rmtree(guest, ignore_errors=True)
    (session.out / "report.json").write_text(
        json.dumps(dict(editor=session.facts, world=session.world, start_coils=coils0, end_coils=coils1, part2_twine=4), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", session.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

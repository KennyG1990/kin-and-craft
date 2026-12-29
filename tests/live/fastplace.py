"""Live trial (#243): placing a large hall shows its outline asynchronously without stalling server ticks.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/fastplace.py run/local-gemini/engine
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import THEA
from housetalk import look, shown
from people import client
from talk import meet, offered, say
from timber import hire, resident


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "grandhall", THEA, "builder stay", "Building")
        meet(s, who)
        wait(lambda: any("build a house" in line for line in offered(s)), 15, "what a builder can be asked")
        say(s, "build a house", "Gladly. Which one?")
        client(s, ".testsay grand hall", "Clicked.")
        wait(lambda: "Right click to build it here" in shown(s), 15, "the placement hint")

        # Activate placement mode and allow any in-flight background camp chunk generation to finish first.
        look(s, (512036.5, 3.0, 512030.5), (512036.5, 3.0, 512034.5), "is in the way")
        time.sleep(2.0)

        s.command("testsite tickwatch", "Tick watch reset.")
        look(s, (512036.5, 3.0, 512030.5), (512036.5, 3.0, 512034.5), "is in the way")
        look(s, (512026.5, 2.55, 512033.5), (512026.5, 3.0, 512037.5), "not level")
        look(s, (512048.5, 3.0, 512032.5), (512048.5, 3.0, 512038.5), "The grand hall can stand here.")
        look(s, (512048.5, 3.0, 512036.5), (512048.5, 3.0, 512042.5), "The grand hall can stand here.")
        look(s, (512046.5, 3.0, 512038.5), (512046.5, 3.0, 512044.5), "The grand hall can stand here.")
        hover_reply = s.command("testsite tickmax", "TickMax")
        s.photo("fastplace-outline")
        s.command("testsite tickwatch", "Tick watch reset.")
        client(s, ".testplace right", "Pressed.")
        wait(lambda: shown(s) == "nothing.", 15, "the order to start")
        click_reply = s.command("testsite tickmax", "TickMax")
        hover_m = re.search(r"TickMax ([0-9.]+) ms over (\d+) ticks", hover_reply)
        click_m = re.search(r"TickMax ([0-9.]+) ms over (\d+) ticks", click_reply)
        assert hover_m and click_m, (hover_reply, click_reply)
        hover_ms, hover_ticks = float(hover_m[1]), int(hover_m[2])
        click_ms, click_ticks = float(click_m[1]), int(click_m[2])
        print(f"  Server tick peaks: hover={hover_ms:.1f} ms ({hover_ticks} ticks), click={click_ms:.1f} ms ({click_ticks} ticks)", flush=True)
        wait(lambda: resident(s, who)[1].get("job") == "builder", 30, "builder to begin grand hall")
        s.photo("fastplace-building")
        assert hover_ms < 60.0, f"Server tick stalled during outline hover: {hover_ms:.1f} ms"
        assert click_ms < 250.0, f"Server tick stalled on placement click: {click_ms:.1f} ms"
        dbg = (s.out / "data/Logs/server-debug.log").read_text("utf-8-sig", errors="replace")
        assert "AskBuilder build reused cached order for grand-hall." in dbg, "Expected cached order reuse on build click"
        print(f"PASS grand hall placed asynchronously without hitch and reused cached order (hover={hover_ms:.1f} ms, click={click_ms:.1f} ms)", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, hoverMs=hover_ms, hoverTicks=hover_ticks, clickMs=click_ms, clickTicks=click_ticks), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

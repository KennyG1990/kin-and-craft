"""Live trial: somebody agrees to join while others are at work, and whoever asked takes their time to say yes (#392).

    python -B tests/live/hiring.py <folder with SocietySim.Cli.dll> [<seconds, 20 at first>]

Everybody in a village has the same clock in the simulation, and it goes on with every step that somebody finishes. A cook is
at work. A guard is asked, and the founder reads the terms for a while before they agree to them. The guard joins, and
nothing is written about it as if it were a fault.
"""
from pathlib import Path
import re
import sys
import time

import load
from server import FOUNDER, ROOT, Server, spot, wait

HOME, PORT = ROOT / "run/hiring", 47896
load.TRADES["guard"] = ("villagersample:resident-halvar", "guard", "Keeping watch")


def main(engine, reads=20):
    s = Server(engine, HOME, PORT)
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        load.hire(s, "cook", (512060, 3, 512021))
        s.do("villagepact keep 2", "The village keeps")
        done = lambda: len(re.findall(r"Society Sim receipt \w+ \S+ completed", s.text()))  # noqa: E731
        wait(lambda: done() >= 2, 120, "the cook to be at work", 1)
        bed = 512062, 3, 512021
        s.host(f"move {FOUNDER} {spot((bed[0], 3, bed[2] - 3))}", 60)
        guard = s.host(f"spawn {load.TRADES['guard'][0]} {spot((bed[0], 3, bed[2] - 5))}")
        assert s.host(f"look {FOUNDER} {spot(bed)}") == spot(bed), "Somebody is in the way of the bed."
        s.do("villagepact bed", "Selected bed")
        ticket = re.search(r"[0-9a-f]{32}", s.do(f"villagepact offer {guard} guard stay", "Considering"))[0]
        wait(lambda: "Keeping watch" in s.do("villagepact review " + ticket), 30, "an answer to the offer", 1)
        before = done()
        time.sleep(int(reads))
        steps = done() - before
        assert steps, "Nobody finished anything meanwhile, so this shows nothing."
        s.do("villagepact confirm " + ticket, "Joined")
        time.sleep(8)
        roster = s.do("villagepact roster", "population")
        assert "population 2" in roster, (f"{steps} steps of the cook meanwhile", roster, [line for line in s.text().splitlines() if "admission failed" in line])
        print(f"PASS the guard joined {reads} s after they agreed, and the cook finished {steps} steps meanwhile", flush=True)
        assert "admission failed" not in s.text()
        s.healthy()
        s.stop()
        # An offer that was made once more has the time in its name.
        asked = [r for r in (s.data / "ModData/villagersample/residents").glob("*/latest.json") if re.search(r"offer/[0-9A-F]{24}/\d+", r.read_text("utf-8"))]
        assert asked, "The offer had not run out yet, so this shows nothing."
        print("PASS the offer had run out by then, and was made once more", flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *map(int, sys.argv[2:]))

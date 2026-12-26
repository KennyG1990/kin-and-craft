"""Live trial: how much of its time a dedicated server spends on a village (#257).

    python -B tests/live/load.py <folder with SocietySim.Cli.dll> [<times seven villagers>]

A server has 33 ms for each step. With more, everything in the world gets slower for all players. This measures every
step with one player and no village, and then with 1, 7 and more villagers with six trades who all work at once. The
server goes before other programs meanwhile. Still, a computer that is less busy gives better numbers.
"""
from itertools import cycle
import json
from pathlib import Path
import re
import subprocess
import sys
import time

from server import FOUNDER, ROOT, Server, spot, wait
from village import CROWD, QUARTERS, SMITH, TRADES

HOME, PORT = ROOT / "run/load", 47822
STEP = 33  # ms


def hire(s, trade, bed):
    """They come, get this bed and agree to stay. Returns who it is."""
    code, agreement, label = SMITH[:3] if trade == "smith" else TRADES[trade][:3]
    s.host(f"move {FOUNDER} {spot((bed[0], 3, bed[2] - 3))}", 60)
    person = s.host(f"spawn {code} {spot((bed[0], 3, bed[2] - 5))}")
    if not any("Founded Trial." in log.read_text("utf-8-sig", errors="replace") for log in (s.log, *s.home.glob("server-main-*.log"))):  # Also before a restart.
        s.do("villagepact found Trial", "Founded Trial.")
        s.do("villagepact newcomer off", "Nobody new comes to Trial.")
        s.do("villagepact keep 0", "The village keeps")
    for attempt in range(5):  # Somebody who walks past between them and the bed is in the way.
        seen = s.host(f"look {FOUNDER} {spot(bed)}")
        try:
            assert seen == spot(bed), seen
            s.do("villagepact bed", "Selected bed")
            break
        except AssertionError:
            if attempt == 4:
                raise
            print("  In the way of the bed:", [p for p in s.host("people") if abs(p["X"] - bed[0]) < 6 and abs(p["Z"] - bed[2]) < 9], flush=True)
            time.sleep(1.5)
    ticket = re.search(r"[0-9a-f]{32}", s.do(f"villagepact offer {person} {agreement.split()[0]} stay", "Considering"))[0]
    wait(lambda: label in s.do("villagepact review " + ticket), 30, "an answer to the offer", 1)
    s.do("villagepact confirm " + ticket, "Joined")
    return person


def engines(s):
    """How many engines run, and how much memory they take."""
    found = subprocess.run(["powershell", "-NoProfile", "-Command", "Get-CimInstance Win32_Process -Filter \"Name='dotnet.exe'\" | "
                            "ForEach-Object { \"$($_.WorkingSetSize) $($_.CommandLine)\" }"], capture_output=True, text=True).stdout
    sizes = [int(line.split()[0]) >> 20 for line in found.splitlines() if str(s.home) in line]
    return len(sizes), sum(sizes)


def measure(s, what, seconds=90):
    before = s.host("pace start")
    time.sleep(seconds)
    after = s.host("pace end")
    steps = sorted(int(ms) for ms, count in after["Steps"].items() for _ in range(count))
    count, memory = engines(s)
    people = s.host("people")
    row = dict(what=what, steps=len(steps), a_second=round(len(steps) / seconds, 1), mean=round(sum(steps) / len(steps), 2),
               middle=steps[len(steps) // 2], most_95=steps[len(steps) * 95 // 100], most_99=steps[len(steps) * 99 // 100], worst=steps[-1],
               late=sum(ms > STEP for ms in steps), memory=after["Memory"], processor=round((after["Seconds"] - before["Seconds"]) / seconds, 2),
               engines=count, engine_memory=memory, at_work=sum(p["Now"]["job"] not in (None, "", "done", "idle") for p in people),
               worked=sum(p["Now"]["job"] not in (None, "", "idle") for p in people))
    print(f"  {what}: {row['mean']} ms a step, 95 of 100 under {row['most_95'] + 1}, worst {row['worst']}, {row['late']} of {row['steps']} late, "
          f"{row['a_second']} a second. {row['at_work']} at work, and {row['worked']} have worked. {row['memory']} MB, {row['processor']} processors, {count} engines with {memory} MB", flush=True)
    return row


def main(engine, times=3):
    s, report = Server(engine, HOME, PORT), []
    s.flags = getattr(subprocess, "HIGH_PRIORITY_CLASS", 0)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.do("time set 12", "time set")
        time.sleep(20)
        s.do("debug logticks 60", "on, threshold")  # The game says itself what took so long.
        report.append(measure(s, "nobody"))
        s.do(f"testsite village:{times}", "Site ready.")
        beds = [(512060 + 2 * n + east, 3, 512021 + south) for east, south in QUARTERS[:times] for n in range(len(CROWD))]
        crowd = []
        for trade, bed in zip(cycle(CROWD), beds):
            if len(crowd) in (1, 7):
                s.do("villagepact keep 9", "The village keeps")
                s.do("time set 12", "time set")  # Some get up at eleven.
                time.sleep(20)
                report.append(measure(s, f"{len(crowd)} villagers"))
                s.do("villagepact keep 0", "The village keeps")
            crowd.append(hire(s, trade, bed))
        s.do("time set 12", "time set")  # Some get up at eleven.
        report.append(measure(s, f"{len(crowd)} villagers without work"))
        s.do("villagepact keep 9", "The village keeps")
        time.sleep(20)
        report.append(measure(s, f"{len(crowd)} villagers"))
        slow = len(re.findall("overloaded", s.text()))
        (s.home / "report.json").write_text(json.dumps(dict(rows=report, overloaded=slow), indent=2), "utf-8")
        last = report[-1]
        assert last["worked"] > .7 * len(crowd), last  # Not everybody can go on: supplies run out.
        # On Windows the server sleeps longer than it wants to. So it is compared with itself, without a village.
        assert last["mean"] < STEP / 3 and last["most_95"] <= STEP and last["a_second"] > .9 * report[0]["a_second"], last
        s.healthy()
        print(f"PASS the server keeps its pace with {len(crowd)} villagers. Report in", s.home, flush=True)
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.process.kill()


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]), *map(int, sys.argv[2:]))

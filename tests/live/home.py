"""Live trial: a builder thinks of a house for so many people, finds a place for it and puts it up alone (#197).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/home.py run/local-01/engine
    python -B tests/live/home.py run/local-01/engine 4
    python -B tests/live/home.py run/local-01/engine 2 room

There is only a chest with materials. Nobody says which rooms, how large, where, or what goes where. Afterwards the
village itself says what it sees: closed rooms without a hole, enough beds, and nothing lost from the chest.
With "room" the builder adds a bedroom to it afterwards (#199).
"""
from collections import Counter
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import THEA, goods
from rooms import cells, rooms as window, seen
from timber import hire, resident


def said(s):
    return (s.out / "data/Logs/client-chat.log").read_text("utf-8-sig", errors="replace")


def main(simulation, people=2, more=None):
    people, report = int(people), {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "home", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        given, spared = goods(s), Counter()
        began = time.monotonic()
        s.command(f"villagepact home {people}", "is thinking about a house for")

        def idea():
            text = said(s)
            assert "no good place" not in text, text[-400:]
            return re.search(r"I will build a house for .*? with (.*), at (-?\d+), (-?\d+), (-?\d+)", text)
        plan = wait(idea, 240, "an idea for a house")
        made_of, door = plan[1], (int(plan[2]) + 512000, int(plan[3]), int(plan[4]) + 512000)
        report.update(rooms=made_of, door=door, thinking=time.monotonic() - began)
        print(f"PASS Thea thought of a house for {people} with {made_of}, at {door}, in {report['thinking']:.0f} s", flush=True)

        def view(name):
            for n, (x, z) in enumerate(((11, 12), (-11, -12))):
                s.aim((door[0] + .5, door[1] + 2, door[2] + .5), (door[0] + x, door[1] + 9, door[2] + z))
                s.photo(f"{name}-{n}")

        steps, stuck, half, refilled = [], [], [], [0]

        def ready(what="the house"):
            now = resident(s, THEA)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not steps or steps[-1] != step:
                steps.append(step)
                print(f"  {time.monotonic() - began:5.0f} s  Thea: {step}", flush=True)
            stuck[:] = (stuck or [time.monotonic()]) if step[1] == "blocked" else []
            assert not stuck or time.monotonic() - stuck[0] < 60, (step, now.get("builderProblem"))
            if "still needs" in (step[0] or "") + now.get("lacking", "") and time.monotonic() - refilled[0] > 15:
                refilled[0] = time.monotonic()
                before = goods(s)
                s.command("testsite more", "Added ")
                now_there = goods(s)
                given.update(now_there - before)
                spared.update(before - now_there)
            if not half and time.monotonic() - began > 300:
                half.append(1)
                view("begun" if what == "the house" else "opened")
            return (step[0] or "") == "Finished " + what
        wait(ready, 2400, "the house")
        report["seconds"] = time.monotonic() - began
        view("house")

        # What the village sees there now.
        def home():
            return [b for b in seen(s) if any(abs(c[0] - door[0]) + abs(c[2] - door[2]) < 6 for r in b["Rooms"] for c in cells(r))]
        window(s, "open")
        house, = wait(home, 60, "the village to see the house")
        window(s, "building", house["Id"])
        s.photo("plan")
        window(s, "close")
        (s.out / "home.json").write_text(json.dumps(house), "utf-8")
        beds = sum(t["What"] == "bed" for r in house["Rooms"] for t in r["Things"])
        report.update(kinds=[r["Kinds"] for r in house["Rooms"]], floor=[len(list(cells(r))) for r in house["Rooms"]], beds=beds)
        assert not house["Gaps"] and all(r["Cover"] == "closed" for r in house["Rooms"]), house
        assert beds == people, (beds, people)
        used = given - goods(s) - spared
        assert used["bed-wood-head-north"] == people and used["door-solid-oak"] >= 1, used
        report["used"] = dict(used)
        print(f"PASS the house stands after {report['seconds'] / 60:.0f} minutes: {report['kinds']}, {beds} beds, {sum(used.values())} parts", flush=True)
        for r in house["Rooms"]:
            spots = list(cells(r))
            middle = [sum(c[n] for c in spots) / len(spots) for n in (0, 2)]
            far = max(spots, key=lambda c: abs(c[0] - middle[0]) + abs(c[2] - middle[1]))
            s.aim((middle[0] + .5, far[1] + .8, middle[1] + .5), (far[0] + .5, far[1], far[2] + .5))
            s.photo("inside-" + str(r["Id"]))
        if more:
            s.command("time set 9", "")
            view("before")
            half.clear()
            began = time.monotonic()
            s.command("villagepact home room", "is thinking about one more room for")
            wait(lambda: ready("the new room"), 2400, "the new room")
            view("room")
            window(s, "open")
            grown = wait(lambda: (found := home()) and sum(t["What"] == "bed" for b in found for r in b["Rooms"] for t in r["Things"]) == beds + 2 and found, 60, "the village to see two more beds")
            window(s, "building", grown[0]["Id"])
            s.photo("plan-room")
            window(s, "close")
            assert len(grown) == 1 and not grown[0]["Gaps"] and all(r["Cover"] == "closed" for r in grown[0]["Rooms"]), grown
            report["room"] = dict(seconds=time.monotonic() - began, kinds=[r["Kinds"] for r in grown[0]["Rooms"]])
            print(f"PASS the new room stands after {report['room']['seconds'] / 60:.0f} minutes, and it is one closed house: {report['room']['kinds']}", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3, 4):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, for how many people, and 'room' for one more room later.")
    try:
        main(Path(sys.argv[1]), *sys.argv[2:])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

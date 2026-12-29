"""Live trial (#600, Batch 17 Phase B): pantry and baker workshop extensions in Creative mode.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/batch17_extensions.py run/sim-v61-rc2/engine [pantry|workshop|both]

Checks:
- Pre-house refusals for home pantry, home workshop baker, and invalid workshop trade.
- Pantry mode: builds a house in Creative mode, adds a pantry extension, inspects rooms and chests,
  captures before/after photos, and verifies a duplicate pantry request is refused.
- Workshop mode: builds a house in Creative mode, adds a baker workshop extension (closed or shelter),
  inspects rooms and oven/chests, captures before/after photos, and verifies a duplicate baker workshop
  request is refused.
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import THEA
from rooms import cells, rooms as window, seen
from timber import hire, resident


def chat_text(s):
    return (s.out / "data/Logs/client-chat.log").read_text("utf-8-sig", errors="replace")


def door_from_match(match):
    return (int(match[1]) + 512000, int(match[2]), int(match[3]) + 512000)


def view(s, door, name):
    s.aim((door[0] + 0.5, door[1] + 2.0, door[2] + 0.5), (door[0] + 11, door[1] + 9, door[2] + 12))
    s.photo(name)


def wait_finished(s, label, what, timeout=2400):
    steps, stuck, began, last_day = [], [], time.monotonic(), time.monotonic()

    def ready():
        nonlocal last_day
        now = resident(s, THEA)[1]
        step = [now.get(k) for k in ("activity", "job", "result")]
        if not steps or steps[-1] != step:
            steps.append(step)
            print(f"  {time.monotonic() - began:5.0f} s  {label}: {step}", flush=True)
        if time.monotonic() - last_day > 90:
            s.command("time set 10", "")
            last_day = time.monotonic()
        stuck[:] = (stuck or [time.monotonic()]) if step[1] == "blocked" else []
        assert not stuck or time.monotonic() - stuck[0] < 60, (label, step, now.get("builderProblem"))
        return (step[0] or "") == "Finished " + what

    wait(ready, timeout, f"{label}: Finished {what}")


def find_building(s, door):
    return [b for b in seen(s) if any(abs(c[0] - door[0]) + abs(c[2] - door[2]) < 7 for r in b["Rooms"] for c in cells(r))]


def wait_building(s, door, predicate, label, timeout=90):
    window(s, "open")
    try:
        def check():
            found = find_building(s, door)
            return found[0] if found and predicate(found[0]) else None
        return wait(check, timeout, label)
    finally:
        window(s, "close")
        time.sleep(1.0)


def chest_count(b):
    return sum(1 for r in b["Rooms"] for t in r["Things"] if t["What"] == "chest")


def bed_count(b):
    return sum(1 for r in b["Rooms"] for t in r["Things"] if t["What"] == "bed")


def build_house(s, label, seen_doors):
    offset = len(chat_text(s))
    s.command("time set 10", "")
    s.command("villagepact home 2", "is thinking about a house for")

    def planned():
        text = chat_text(s)[offset:]
        assert "no good place" not in text, text[-400:]
        return re.search(r"I will build a house for .*? with .*?, at (-?\d+), (-?\d+), (-?\d+)", text)

    match = wait(planned, 240, f"{label} plan")
    door = door_from_match(match)
    assert door not in seen_doors, (door, seen_doors)
    seen_doors.add(door)
    print(f"  {label} planned at {door}", flush=True)
    wait_finished(s, label, "the house")
    house = wait_building(s, door, lambda b: bed_count(b) == 2 and not b["Gaps"], f"{label} registered")
    assert all(r["Cover"] == "closed" for r in house["Rooms"]), house
    return door, house


def run_pantry(s, seen_doors, report):
    door1, house1 = build_house(s, "House 1", seen_doors)
    rooms1_before, chests1_before = len(house1["Rooms"]), chest_count(house1)
    view(s, door1, "house1-before")
    print(f"  House 1 before: rooms={rooms1_before}, chests={chests1_before}, beds={bed_count(house1)}", flush=True)

    offset = len(chat_text(s))
    s.command("time set 10", "")
    s.command("villagepact home pantry", "is thinking about adding a pantry to")

    def pantry_plan():
        text = chat_text(s)[offset:]
        assert "found no way to add a room" not in text, text[-400:]
        return re.search(r"I will add a pantry to .*? at (-?\d+), (-?\d+), (-?\d+)", text)

    mp = wait(pantry_plan, 240, "Pantry plan")
    print(f"  Pantry planned: {mp[0]}", flush=True)
    wait_finished(s, "Pantry", "the new room")
    grown1 = wait_building(
        s,
        door1,
        lambda b: not b["Gaps"] and (len(b["Rooms"]) > rooms1_before or chest_count(b) > chests1_before),
        "House 1 pantry registered",
    )
    assert all(r["Cover"] == "closed" for r in grown1["Rooms"]), grown1
    view(s, door1, "house1-pantry-after")
    report["house1"] = dict(
        door=door1,
        rooms_before=rooms1_before,
        chests_before=chests1_before,
        rooms_after=len(grown1["Rooms"]),
        chests_after=chest_count(grown1),
        kinds_after=[r["Kinds"] for r in grown1["Rooms"]],
    )
    print(f"PASS Arm 1b: pantry added to House 1 ({report['house1']})", flush=True)

    # Already-extended house must refuse a duplicate pantry.
    s.command("villagepact home pantry", "There is no house that can have a pantry.", refused=True)
    print("PASS Arm 1c: refused duplicate pantry on House 1", flush=True)
    return door1, len(grown1["Rooms"])


def run_workshop(s, seen_doors, report, prior_rooms=None):
    door2, house2 = build_house(s, "House 2", seen_doors)
    rooms2_before = len(house2["Rooms"])
    view(s, door2, "house2-before")
    print(f"  House 2 before: rooms={rooms2_before}, kinds={[r['Kinds'] for r in house2['Rooms']]}", flush=True)

    offset = len(chat_text(s))
    s.command("time set 10", "")
    s.command("villagepact home workshop baker", "is thinking about adding a baker workshop to")

    def workshop_plan():
        text = chat_text(s)[offset:]
        assert "found no way to add a room" not in text, text[-400:]
        return re.search(r"I will add a baker workshop to .*? at (-?\d+), (-?\d+), (-?\d+)", text)

    mw = wait(workshop_plan, 240, "Baker workshop plan")
    target_door = door_from_match(mw)
    target_before = prior_rooms[target_door] if prior_rooms and target_door in prior_rooms else rooms2_before
    print(f"  Baker workshop planned on {target_door}: {mw[0]}", flush=True)
    wait_finished(s, "Baker workshop", "the new room")
    grown2 = wait_building(
        s,
        target_door,
        lambda b: not b["Gaps"] and (
            len(b["Rooms"]) > target_before
            or any("oven" in t["What"] for r in b["Rooms"] for t in r["Things"])
        ),
        "Baker workshop registered",
    )
    assert all(r["Cover"] in ("closed", "shelter") for r in grown2["Rooms"]), grown2
    view(s, target_door, "house2-workshop-after")
    report["house2"] = dict(
        door=door2,
        workshop_target=target_door,
        rooms_before=target_before,
        rooms_after=len(grown2["Rooms"]),
        covers=[r["Cover"] for r in grown2["Rooms"]],
        kinds_after=[r["Kinds"] for r in grown2["Rooms"]],
    )
    print(f"PASS Arm 2: baker workshop added ({report['house2']})", flush=True)

    if prior_rooms is None:
        s.command("villagepact home workshop baker", "There is no eligible house that can have a baker workshop.", refused=True)
        print("PASS Arm 2b: refused duplicate baker workshop", flush=True)


def main(simulation, mode="both"):
    if mode not in ("pantry", "workshop", "both"):
        raise SystemExit(f"Unknown mode '{mode}'. Use pantry, workshop, or both.")
    report = dict(mode=mode)
    seen_doors, prior_rooms = set(), {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "home", THEA, "builder stay", "Building", hour=10, keep=0)
        # Empty the main supply chest (Creative mode supplies materials virtually) so doorway salvage
        # returned to SupplyPos in a player-founded village always has room.
        s.command("testsite block:512060,3,512026,air", "Was ")
        s.command("testsite block:512060,3,512026,chest-south", "Was air")
        s.command("testsite block:512062,3,512026,chest-south", "Was air")
        s.command("testsite block:512064,3,512026,chest-south", "Was air")

        # Arm 1a: pre-house refusals.
        s.command("villagepact home pantry", "There is no house that can have a pantry.", refused=True)
        s.command("villagepact home workshop baker", "There is no eligible house that can have a baker workshop.", refused=True)
        s.command("villagepact home workshop invalidtrade", "No workshop extension is known for invalidtrade.", refused=True)
        print("PASS Arm 1a: pre-house pantry/workshop/invalidtrade refusals", flush=True)

        if mode in ("pantry", "both"):
            d1, r1 = run_pantry(s, seen_doors, report)
            prior_rooms[d1] = r1

        if mode in ("workshop", "both"):
            run_workshop(s, seen_doors, report, prior_rooms if mode == "both" else None)

        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
    print(f"PASS batch17_extensions ({mode}). Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Usage: batch17_extensions.py <SocietySim engine dir> [pantry|workshop|both]")
    try:
        main(Path(sys.argv[1]), sys.argv[2] if len(sys.argv) == 3 else "both")
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

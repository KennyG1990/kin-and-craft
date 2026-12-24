"""Live trial: the village knows its buildings, and the player gives them names.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/rooms.py run/local-01/engine [hamlet.json]

A hamlet from the module library is put up in the game. The village has to see the rooms that they were made for, find
a hole in a wall, keep the names from the player when the game is closed and opened again, and a smith has to stay out of
the smithy that nobody may use. Without a file the hamlet is made first, which needs the .NET SDK.
"""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import arrive, entity, join, resident

HEART = (512000, 3, 511990)  # The middle of the village. The houses stand around here.
SMITH = "villagersample:resident-bera"


def hamlet(s, ready):
    file = s.out / "hamlet.json"
    if ready:
        shutil.copyfile(ready, file)
    else:
        subprocess.run(["dotnet", "run", "--project", str(ROOT / "tests/modules"), "-c", "Release", "--", "--rooms", "--hamlet", str(file)], check=True, cwd=ROOT)
    return json.loads(file.read_text("utf-8"))["buildings"]


def rooms(s, op, value=None, answer="Turned."):
    text = f".testrooms {op}" + (f" {value}" if value is not None else "")
    replies = s.api("command", {"text": text, "wait_ms": 750})["replies"]
    assert any(answer in r["text"] for r in replies), (text, replies)
    time.sleep(.6)


def seen(s):
    """All that the window knows now."""
    file = s.out / "seen.json"
    file.unlink(missing_ok=True)
    rooms(s, "tell")
    return json.loads(file.read_text("utf-8"))["Buildings"]


def cells(room):
    rows = room["Rows"]
    return {(rows[n] + x, rows[n + 1], rows[n + 2]) for n in range(0, len(rows), 4) for x in range(rows[n + 3])}


def at(known, place):
    """The building and the room at a place."""
    for b in known:
        for r in b["Rooms"]:
            if tuple(place) in cells(r):
                return b, r
    return None, None


def compare(plan, known):
    """What the village sees otherwise than the library meant it."""
    wrong, count = [], 0
    for b in plan:
        homes = {}
        for r in b["rooms"]:
            count += 1
            place = [m + d for m, d in zip(HEART, r["at"])]
            house, room = at(known, place)
            what = f"{b['name']}: {r['kinds'][:1] or ['nothing']} of {r['floor']}"
            if room is None:
                wrong.append(what + " was not found")
                continue
            homes.setdefault(r["building"], set()).add(house["Id"])
            if room["Kinds"] != r["kinds"]:
                wrong.append(f"{what} is {room['Kinds']}")
            if sum(room["Rows"][3::4]) != r["floor"]:
                wrong.append(f"{what} has {sum(room['Rows'][3::4])} floor")
            if room["Cover"] != r["cover"]:
                wrong.append(f"{what} is {room['Cover']} instead of {r['cover']}")
        wrong += [f"{b['name']} is {len(h)} buildings" for h in homes.values() if len(h) > 1]
        for house in {i for h in homes.values() for i in h}:
            gaps = next(k for k in known if k["Id"] == house)["Gaps"]
            if gaps:
                wrong.append(f"{b['name']} has holes: " + ", ".join(f"{g['What']} {g['X']},{g['Y']},{g['Z']}" for g in gaps[:4]))
    return wrong, count


def told(s):
    logs = (s.out / "data/Logs/server-debug.log").read_text("utf-8-sig", errors="replace").splitlines()
    return [line.split("] ", 1)[-1] for line in logs if "The village knows" in line][-1:]


def places(plan, name, kind):
    house = next(b for b in plan if b["name"] == name)
    return next([m + d for m, d in zip(HEART, r["at"])] for r in house["rooms"] if kind in r["kinds"])


def main(simulation, ready=None):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        plan, report = hamlet(s, ready), {}
        try:
            trial(s, plan, report)
        finally:
            (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT))


def handbook(s):
    """The guide in the game's own handbook, from the button in the window."""
    rooms(s, "open")
    rooms(s, "guide")
    rooms(s, "page", answer="Page villagersample-rooms of guide")
    s.photo("guide")
    rooms(s, "page", 100, "Page villagersample-rooms")
    s.photo("guide-end")
    rooms(s, "page", "villagersample-roomneeds", "Page villagersample-roomneeds of guide")
    s.photo("needs")
    rooms(s, "page", 100, "Page villagersample-roomneeds")
    s.photo("needs-end")
    rooms(s, "page", "close")
    print("PASS the handbook of the game explains the rooms, and the window leads there", flush=True)


def trial(s, plan, report):
    s.command("time set 10", "")
    s.command("time calendarspeedmul 0.1", "")
    s.api("teleport", dict(zip("xyz", (HEART[0] + .5, HEART[1], HEART[2] + .5))))
    time.sleep(3)
    smith = arrive(s, SMITH, HEART[0] + 2.5, HEART[2] + .5)
    s.command("villagepact found Hamlet", "Founded Hamlet.")
    s.command("villagepact newcomer off", "Nobody new comes to Hamlet.")  # Everybody here is part of the trial.
    print(s.command("testsite hamlet", " 0 did not stay"))
    s.api("teleport", dict(x=HEART[0] + .5, y=HEART[1] + 30, z=HEART[2] + 42))
    rooms(s, "open")
    began = time.time()
    much = sum(len(b["rooms"]) for b in plan)

    def everything():
        known = seen(s)
        return known if sum(len(b["Rooms"]) for b in known) >= much else None
    try:
        known = wait(everything, 60, "all rooms")
    except TimeoutError:
        known = seen(s)
    report["seconds"] = time.time() - began
    (s.out / "first.json").write_text(json.dumps(known), "utf-8")
    wrong, count = compare(plan, known)
    report["wrong"] = wrong
    print("\n".join(wrong) or "Nothing is different.", told(s), flush=True)
    s.photo("window")
    rooms(s, "close")
    rooms(s, "colours")
    s.aim((HEART[0], 3, HEART[2]), (HEART[0] + .5, HEART[1] + 34, HEART[2] + 40))
    s.photo("colours")
    rooms(s, "colours")
    assert not wrong, wrong
    print(f"PASS the village sees the {count} rooms of {len(plan)} buildings for what they were made for", flush=True)

    handbook(s)

    # Names, through the window.
    kitchen = places(plan, "Family house on two storeys", "kitchen")
    empty_smithy, own_smithy = places(plan, "Smithy", "smithy"), places(plan, "Smith's house", "smithy")
    s.api("teleport", dict(x=kitchen[0] + .5, y=kitchen[1], z=kitchen[2] + .5))
    rooms(s, "open")
    house, room = at(known, kitchen)
    rooms(s, "building", house["Id"])
    rooms(s, "name", "Old_mill_house")
    rooms(s, "room", room["Id"])
    rooms(s, "name", "Ada's_kitchen")
    s.photo("named")
    rooms(s, "floor", 1)
    s.photo("upstairs")
    b, r = at(known, empty_smithy)
    rooms(s, "building", b["Id"])
    rooms(s, "room", r["Id"])
    rooms(s, "keep")
    b, r = at(known, own_smithy)
    rooms(s, "building", b["Id"])
    rooms(s, "name", "Bera's_house")
    s.photo("house")

    def labelled(known):
        (b1, r1), (_, r2), (b3, _) = at(known, kitchen), at(known, empty_smithy), at(known, own_smithy)
        return [b1["Name"], r1["Name"], r2["Keep"], b3["Name"]] == ["Old mill house", "Ada's kitchen", True, "Bera's house"]
    wait(lambda: labelled(seen(s)), 15, "the names")
    rooms(s, "close")
    text = s.command("villagepact room", "Old mill house")
    assert "Ada's kitchen (kitchen)" in text, text
    print("PASS the player names a house and a room, and keeps everybody out of another one", flush=True)

    # The front door. It leads into the living room or into the smithy, whichever looks to the village, until the player says otherwise.
    def front(known):
        b = at(known, own_smithy)[0]
        return b, next(r["Kinds"][0] for r in b["Rooms"] if r["Id"] == b["Doors"][0]["Room"])
    b, kind = front(known)
    report["doors"] = {k["Id"]: [[next(r["Kinds"][:1] for r in k["Rooms"] if r["Id"] == d["Room"]), d["Side"]] for d in k["Doors"]] for k in known}
    assert kind in ("livingroom", "smithy") and len({d["Room"] for d in b["Doors"]}) > 1 and not b["Picked"], b["Doors"]
    assert all(k["Doors"] for k in known), [k["Id"] for k in known if not k["Doors"]]
    rooms(s, "open")
    rooms(s, "building", b["Id"])
    s.photo("front")
    mine = next(n for n, d in enumerate(b["Doors"]) if d["Room"] != b["Doors"][0]["Room"])
    rooms(s, "front", mine + 1)
    chosen = wait(lambda: [f for f in [front(seen(s))] if f[0]["Picked"]], 15, "another front door")[0]
    assert chosen[1] != kind and chosen[0]["Doors"][0] == b["Doors"][mine], chosen
    s.photo("front-chosen")
    rooms(s, "close")
    text = s.command("villagepact building", "Old mill house")
    assert "Front door: " in text, text
    print("PASS every building has a front door, and the player chooses another one", flush=True)

    # A smith without a workplace.
    beds = [t for b, r in [at(known, own_smithy)] for k in b["Rooms"] for t in k["Things"] if t["What"] == "bed"]
    bed = (beds[0]["X"], beds[0]["Y"], beds[0]["Z"])
    free = next(c for r in at(known, own_smithy)[0]["Rooms"] for c in cells(r)
                if max(abs(c[0] - bed[0]), abs(c[2] - bed[2])) == 1 and all((t["X"], t["Z"]) != (c[0], c[2]) for t in r["Things"]))
    there = entity(s, SMITH)
    join(s, smith, "smith", "Smithing", bed, (free[0] + .5, free[1], free[2] + .5), (there["x"] + 1.5, there["y"], there["z"]))
    text = s.command("villagepact workplace", "smith")
    report["workplace"] = text
    assert "Bera's house" in text, text
    rooms(s, "open")
    b, r = at(wait(lambda: [k for k in [seen(s)] if at(k, own_smithy)[1]["Works"]], 20, "somebody to work there")[0], own_smithy)
    assert r["Works"] == ["Bera"] and any(k["Lives"] == ["Bera"] for k in b["Rooms"]), b
    rooms(s, "building", b["Id"])
    rooms(s, "room", r["Id"])
    s.photo("smithy")
    me = wait(lambda: [now for now in [resident(s, SMITH)[1]] if "Bera's house" in now.get("home", "") and "Bera's house" in now.get("workplace", "")], 90, "the names on their own page")[0]
    report["page"] = [me["home"], me["workplace"]]
    print("PASS the smith takes the smithy that they may use, and the window shows where they live and work", flush=True)

    # A hole in a wall, and the wall whole again.
    wall = next(p for p in next(b for b in plan if b["name"] == "Smith's house")["parts"] if p[3] in ("wall", "stone") and p[1] == 1 and
                sum(tuple(m + d for m, d in zip(HEART, (p[0] + x, 0, p[2] + z))) in {c for k in b["Rooms"] for c in cells(k)} for x, z in ((1, 0), (-1, 0), (0, 1), (0, -1))) == 1)
    spot = [m + d for m, d in zip(HEART, wall[:3])]
    was = s.command(f"testsite block:{','.join(map(str, spot))},air", "Was ").removeprefix("Was ")
    gaps = wait(lambda: at(seen(s), own_smithy)[0]["Gaps"], 20, "the hole")
    report["hole"] = [spot, gaps]
    s.photo("hole")
    assert len(gaps) == 1 and sum(abs(gaps[0][k] - v) for k, v in zip("XYZ", spot)) <= 1, (spot, gaps)
    s.command(f"testsite block:{','.join(map(str, spot))},{was}", "Was ")
    wait(lambda: not at(seen(s), own_smithy)[0]["Gaps"], 20, "the whole wall")
    assert labelled(seen(s))
    print("PASS a hole in the wall is found, and it is gone when the wall is whole", flush=True)

    s.stop()
    s.play()
    s.api("teleport", dict(x=HEART[0] + .5, y=HEART[1], z=HEART[2] + .5))
    rooms(s, "open")

    def reopened():
        # The window is open at once, and what the village knows comes a moment later.
        try:
            known = seen(s)
        except AssertionError:
            return None
        return known if sum(len(b["Rooms"]) for b in known) >= much else None
    again = wait(reopened, 60, "the rooms after opening the world again")
    assert labelled(again) and not compare(plan, again)[0], compare(plan, again)[0]
    assert {b["Id"] for b in again} == {b["Id"] for b in known}, "the buildings have other numbers"
    assert front(again)[0]["Picked"] and front(again)[1] == chosen[1], front(again)[0]["Doors"]
    print("PASS all names are still there after the game was closed", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        sys.exit(__doc__)
    try:
        main(*sys.argv[1:])
    except Refused as problem:
        sys.exit(f"Not started. {problem}")

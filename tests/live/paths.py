"""Live trial: the village plans paths between its front doors, villagers follow them, and the grass wears off (#230).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/paths.py run/local-01/engine [hamlet.json]

The same hamlet as in rooms.py, on a lawn. A smith who sleeps on the other side of the village goes to bed in the evening.
The rest of the wear comes from the test mod, as if people had lived there for some days.
"""
from collections import Counter
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from rooms import HEART, SMITH, cells, hamlet, rooms, seen
from timber import arrive, entity, join, resident


def paths(s):
    file = s.out / "paths.json"
    file.unlink(missing_ok=True)
    s.command("testsite paths", "Paths ")
    return {(x, z): (y, times, block) for x, y, z, times, block in json.loads(file.read_text("utf-8"))}


def pieces(net):
    """How many paths there are that do not touch each other."""
    left, count = set(net), 0
    while left:
        count += 1
        todo = [left.pop()]
        while todo:
            x, z = todo.pop()
            for c in [(x + a, z + b) for a in (-1, 0, 1) for b in (-1, 0, 1)]:
                if c in left:
                    left.remove(c)
                    todo.append(c)
    return count


def above(s, name):
    s.aim((HEART[0], 3, HEART[2]), (HEART[0] + .5, HEART[1] + 52, HEART[2] + 14))
    s.photo(name)


def lines(s):
    logs = (s.out / "data/Logs/server-debug.log").read_text("utf-8-sig", errors="replace").splitlines()
    return [line.split("] ", 1)[-1] for line in logs if "The paths of the village have" in line] or [""]


def main(simulation, ready=None):
    report = {}
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        plan = hamlet(s, ready)
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.api("teleport", dict(zip("xyz", (HEART[0] + .5, HEART[1], HEART[2] + .5))))
        time.sleep(3)
        smith = arrive(s, SMITH, HEART[0] + 2.5, HEART[2] + .5)
        s.command("villagepact found Hamlet", "Founded Hamlet.")
        s.command("villagepact newcomer off", "Nobody new comes to Hamlet.")  # Everybody here is part of the trial.
        s.command("testsite hamlet", " 0 did not stay")
        s.command("testsite lawn", "Lawn of ")
        began = time.monotonic()
        rooms(s, "open")
        much = sum(len(b["rooms"]) for b in plan)
        known = wait(lambda: [k for k in [seen(s)] if sum(len(b["Rooms"]) for b in k) >= much], 60, "all rooms")[0]
        rooms(s, "close")
        fronts = {b["Id"]: (b["Doors"][0]["OutX"], b["Doors"][0]["OutZ"]) for b in known}

        # A path begins where the ground does: a few steps away when there is a porch, and outside the gate of a yard.
        yards = {b["Id"] for b in known if next(r for r in b["Rooms"] if r["Id"] == b["Doors"][0]["Room"])["Cover"] == "yard"}

        def apart(net):
            return [i for i, f in fronts.items() if not any(abs(f[0] - x) + abs(f[1] - z) <= (10 if i in yards else 3) for x, z in net)]

        def joined():
            net = paths(s)
            return net if not apart(net) and "0 doors have none" in lines(s)[-1] else None
        try:
            net = wait(joined, 40, "a path to every front door")
        finally:
            net = paths(s)
            report.update(seconds=time.monotonic() - began, fronts=fronts, cells=len(net), pieces=pieces(net),
                          apart=apart(net), told=lines(s)[-1:])
            (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        inside = {(c[0], c[2]) for b in known for r in b["Rooms"] if r["Cover"] != "yard" for c in cells(r)}
        assert report["pieces"] == 1 and not set(net) & inside, report
        above(s, "lawn")
        print(f"PASS paths of {len(net)} blocks join the front doors of {len(fronts)} buildings", flush=True)

        # In the evening the smith goes to bed at the other end of the village.
        there = entity(s, SMITH)
        beds = [((t["X"], t["Y"], t["Z"]), house, r) for house in known for r in house["Rooms"] for t in r["Things"] if t["What"] == "bed"]
        beds.sort(key=lambda b: -abs(b[0][0] - there["x"]) - abs(b[0][2] - there["z"]))
        taken = {(t["X"], t["Z"]) for _, house, _ in beds for r in house["Rooms"] for t in r["Things"]}
        bed, house, free = next((b, h, c) for b, h, r in beds for c in sorted(cells(r))
                                if c[1] == b[1] and abs(c[0] - b[0]) + abs(c[2] - b[2]) == 1 and (c[0], c[2]) not in taken)
        join(s, smith, "smith stay", "Smithing", bed, (free[0] + .5, free[1], free[2] + .5), (there["x"] + 1.5, there["y"], there["z"]))
        # Night owls go to bed at about one. By then an early riser who needs little sleep is nearly up again.
        s.command("time set " + ("1:45" if "nightowl" in resident(s, SMITH)[1]["traits"] else "23:00"), "")
        track = []

        def asleep():
            now, here = resident(s, SMITH)[1], entity(s, SMITH)
            track.append((int(here["x"] // 1), int(here["z"] // 1)))
            return "Sleep" in (now.get("activity") or "") or now.get("job") == "sleeping"
        try:
            wait(asleep, 150, "the smith to go to bed")
        finally:
            report["track"] = track
            report["evening"] = resident(s, SMITH)[1]
            (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        way = [c for n, c in enumerate(track) if c not in inside and (n == 0 or track[n - 1] != c)]
        near = [any((x + a, z + b) in net for a in (-1, 0, 1) for b in (-1, 0, 1)) for x, z in way]
        # They come from the middle of the lawn. What counts is the way from the first step on a path to the last one.
        between = near[near.index(True):len(near) - near[::-1].index(True)] if any(near) else []
        report["walked"] = [len(way), len(between), sum(between)]
        assert len(between) > 15 and sum(between) > .9 * len(between), report["walked"]
        print(f"PASS on their way to bed they kept to the paths at {sum(between)} of {len(between)} places", flush=True)
        assert any(times for _, times, _ in paths(s).values()), "Nobody left a trace."

        s.command("time set 10", "")
        s.command("testsite tread:4", "Walked.")
        first = Counter(block for *_, block in paths(s).values())
        above(s, "some-days")
        s.command("testsite tread:17", "Walked.")
        last = Counter(block for *_, block in paths(s).values())
        report.update(first=first, last=last)
        (s.out / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        above(s, "trodden")
        door = fronts[house["Id"]]
        s.aim((door[0] + .5, 3, door[1] + .5), (HEART[0] + .5, 9, HEART[2] + 6))
        s.photo("way")
        assert first["soil-medium-sparse"] > .8 * len(net) and last["packeddirt-trampledearth"] > .9 * len(net), (first, last)
        print("PASS the grass gets thinner where they walk, until bare earth is left", flush=True)
        s.healthy()
        s.stop()
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, and a hamlet file if there is one.")
    try:
        main(Path(sys.argv[1]), *sys.argv[2:])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

"""#700: pictures of a fishpond at a natural coast, in the game of a player.

    python -B tests/live/pondview.py <engine folder> <folder for the pictures> [number of the bay] [days]

It needs VS_EDITOR_HOME, and the bays that tests/live/fishpond.py has written down. The wall is three blocks thick, as the old ones were: loose stone on both sides, rubble between them, and flat stones on top. The gate stands
in a passage through it. After some weeks the fish and the algae are there.
"""
import json
import os
import random
import shutil
import sys
import time
from pathlib import Path

import editor
from editor import ROOT, Session


def plan(bay, rock="basalt", wide=2):
    """Every block of a thick wall, with a gate of so many pieces."""
    top, along, side = bay["top"], bay["along"], bay["side"]
    out = -side  # From the pond to the sea.
    deep = {(x, z): d for x, z, d in bay["deep"]}
    water = {tuple(c) for c in bay["water"]}
    gx, gz = bay["gate"]
    step = (0, out) if along else (out, 0)
    beside = (1, 0) if along else (0, 1)
    line = [tuple(w) for w in bay["wall"]]
    gates = [(gx + beside[0] * n, gz + beside[1] * n) for n in range(wide)]
    gates = [g for g in gates if g in line] or [(gx, gz)]
    luck, put = random.Random(7), []
    # From one block into the land on each side, so that it looks grown together with the shore.
    ends = [(line[0][0] - beside[0], line[0][1] - beside[1]), (line[-1][0] + beside[0], line[-1][1] + beside[1])]
    for row, kind in ((0, "loose"), (1, "rubble"), (2, "loose")):
        for w in ends[:1] + line + ends[1:]:
            x, z = w[0] + step[0] * row, w[1] + step[1] * row
            passage = w in gates
            bottom = top - 6
            if passage:
                if row == 1:
                    put.append(f"kinandcraft:makaha-standard-clear-{'north' if along else 'east'} {x} {top} {z}")
                put += [f"kinandcraft:kuapa-loose-whole-{rock} {x} {y} {z}" for y in range(bottom, top)] if row == 1 else []
                continue
            put += [f"kinandcraft:kuapa-{kind}-whole-{rock} {x} {y} {z}" for y in range(bottom, top + 1)]
            if w not in ends:
                put.append(f"kinandcraft:kuapa-cap-whole-{rock} {x} {top + 1} {z}")
    middle = (gates[0][0] + step[0], gates[0][1] + step[1])
    return put, middle, step, beside, water, deep, luck


def main(engine, out, number=1, days=72):
    out, number, days = Path(out).resolve(), int(number), int(days)
    bay = sorted(json.loads((ROOT / "run/fishpond/bays.json").read_text("utf-8")), key=lambda b: -b["volume"])[number]
    put, (gx, gz), step, beside, water, *_ = plan(bay)
    top = bay["top"]
    out.mkdir(parents=True, exist_ok=True)
    file = out / "wall.txt"
    file.write_text("\n".join(put), "utf-8")
    mod = editor.country(ROOT)
    (mod / "Country.cs").unlink()
    shutil.copy2(ROOT / "tests/live/Coast/Coast.cs", mod / "Coast.cs")
    camera = Path(os.environ.get("FILM_CAMERA", ROOT / "tests/live/FilmCamera"))
    with Session(engine, [mod] + ([camera] if camera.exists() else [])) as s:
        s.command("gamemode creative", "")
        s.command("time set 10", "")
        s.api("command", {"text": "/weather setprecip -1", "wait_ms": 500})
        s.api("command", {"text": "/weather setw still", "wait_ms": 500})
        s.api("teleport", dict(x=gx, y=top + 12, z=gz))
        time.sleep(15)
        s.command(f"coast {file}", "Put down")
        time.sleep(4)
        views = {"sea": (step[0] * 13 + beside[0] * 9, 7, step[1] * 13 + beside[1] * 9, 0), "gate": (-step[0] * 4.5 + beside[0] * 2.5, 2.6, -step[1] * 4.5 + beside[1] * 2.5, 0),
                 "walk": (beside[0] * 7 + step[0] * .5, 3.2, beside[1] * 7 + step[1] * .5, .5), "pond": (-step[0] * 14 - beside[0] * 8, 11, -step[1] * 14 - beside[1] * 8, 0), "above": (-step[0] * 6, 26, -step[1] * 6, 0)}

        def shots(when):
            for name, (dx, dy, dz, low) in views.items():
                s.api("command", {"text": f".film hold {gx + .5 + dx} {top + dy} {gz + .5 + dz} {gx + .5} {top + .6 + low} {gz + .5}", "wait_ms": 500})
                time.sleep(3)
                s.photo(f"{when}-{name}")
                shutil.copy2(s.out / f"{when}-{name}.png", out)
                print(when, name, flush=True)
            s.api("command", {"text": ".film off", "wait_ms": 300})
        shots("new")
        for _ in range(days // 9):
            s.command("time add 9 days", "")
            time.sleep(4)
        s.command("time set 10", "")
        s.api("teleport", dict(x=gx + beside[0] * 10, y=top + 4, z=gz + beside[1] * 10))
        time.sleep(40)
        shots("later")
        s.healthy()
    print("PASS the pond stands at a natural coast, look at the pictures", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

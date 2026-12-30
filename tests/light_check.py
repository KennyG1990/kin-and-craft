"""#621: every room in the rock and below a house is bright enough by its own lamps, whatever it is joined to.

    python -B tests/light_check.py

Creatures appear where the light is 7 or less. The check of whole buildings (tests/modules) counts the light of the rooms next door as well, so a room could pass beside a bright one and be too dark beside
a passage. Here the doors are shut and the neighbours dark.
"""
import copy
import glob
import json
from pathlib import Path

HERE = Path(__file__).resolve().parents[1] / "Villagers/assets/kinandcraft/config/villagermodules"
LIGHT = {"sconce": 14, "lantern": 18, "chandelier": 24, "lamp": 11}  # As the game has it for the blocks in shared.json.
LEAST = 8
STEPS = (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)
shared = json.loads((HERE / "shared.json").read_text("utf-8"))


def dark(room):
    """The places to stand that are too dark, the darkest first."""
    signs, ports, what = {**shared["signs"], **(room.get("signs") or {})}, room.get("ports") or {}, {}
    for y, rows in enumerate(room["levels"]):
        for z, row in enumerate(rows):
            for x, sign in enumerate(row):
                word = ports.get(sign) or signs.get(sign) or sign
                what[x, y, z] = "" if sign == "." else "outside" if sign == " " else word.split()[0]

    def solid(c):
        return what.get(c, "outside") in ("outside", "door", "portal") or shared["roles"].get(what[c], {}).get("fill") == "solid"
    light = {c: LIGHT[w] for c, w in what.items() if w in LIGHT}
    todo = sorted(light, key=light.get)
    while todo:
        c = todo.pop()
        for step in STEPS:
            n = tuple(a + b for a, b in zip(c, step))
            if not solid(n) and light.get(n, 0) < light[c] - 1:
                light[n] = light[c] - 1
                todo.append(n)
        todo.sort(key=light.get)
    stands = [(x, y, z) for (x, y, z), w in what.items() if w == "" and (y == 0 or solid((x, y - 1, z))) and what.get((x, y + 1, z), "") == ""]
    return sorted((light.get(c, 0), c) for c in stands if light.get(c, 0) < LEAST)


def main():
    rooms = [json.loads(Path(f).read_text("utf-8")) for f in sorted(glob.glob(str(HERE / "modules/*/*.json")))]
    rooms = [r for r in rooms if r.get("storey") in ("rock", "under")]
    assert len(rooms) > 50, f"Only {len(rooms)} rooms found"
    bad = {r["name"]: dark(r) for r in rooms if dark(r)}
    for name, cells in bad.items():
        print(f"FAIL {name}: {len(cells)} places are too dark, such as {cells[0][1]} with light {cells[0][0]}")
    # It would notice a lamp that is missing.
    store = copy.deepcopy(next(r for r in rooms if r["name"] == "rock-storehouse"))
    lamps = [k for k, v in store["signs"].items() if v.startswith("sconce")]
    store["levels"] = [["".join("." if c in lamps else c for c in row) for row in level] for level in store["levels"]]
    assert dark(store), "A storehouse without lamps passes"
    print(f"{'FAIL' if bad else 'PASS'} {len(rooms)} rooms in the rock and below houses, {len(bad)} of them too dark somewhere")
    return 1 if bad else 0


if __name__ == "__main__":
    raise SystemExit(main())

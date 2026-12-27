"""Live trial: where a path goes up or down, somebody lays a stair, and it faces the way the path runs (#629).

    python -B tests/live/stairs.py <folder with SocietySim.Cli.dll> <saved world> [stairs]

The saved world has a camp on uneven ground with worn paths. Their chest gets stones, and there is soil. Nobody gives an order. So many
stairs have to come about, each with its low side to the lower cell of the path. A flat piece that lies at such a place already makes room
for a stair. The server ends once in the middle of it, and every stone, every piece of soil and every flat piece is somewhere afterwards.
Then people walk over the stairs.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/stairs", 48118
EARTH, FLAT, STAIR = "packeddirt-trampledearth", "stonepath-", "stonepathstairs-"
WAYS = {"north": (0, -1), "east": (1, 0), "south": (0, 1), "west": (-1, 0)}


def main(engine, saved, most=8):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    spot, told, began = {}, {}, time.monotonic()

    def begin():
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")  # It stays day.
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        spot["at"] = at
        return [m + n for m, n in zip((MIDDLE, 0, MIDDLE), at)]

    def look():
        s.healthy()
        here = near(s, spot["at"], 96)
        for p in here:
            now = p["Now"]["activity"]
            if told.get(p["Name"]) != now:
                told[p["Name"]] = now
                if re.search("stone path", now or ""):
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
        return here

    def goods():
        all_ = Counter(s.host(f"chests {low} {high}"))
        for p in near(s, spot["at"], 96):
            all_.update(p["Pack"] or {})
        return Counter({k: n for k, n in all_.items() if k.startswith(("stone-", "soil-", FLAT, STAIR)) or k == EARTH})

    def land():
        """The height of the ground in each cell of the paths, and what lies there."""
        cells = {(int(a), int(b)) for v in s.host("steps at") for c in v["At"] for a, b in [c.split(",")]}
        ground = {}
        for part in range(x - 48, x + 48, 24):  # The answer is long.
            for k, v in s.host(f"cells {part},{y - 20},{z - 48} {part + 23},{y + 20},{z + 48} soil-|packeddirt|stonepath|gravel|sand|rock|muddygravel|peat|clay|forestfloor").items():
                cx, cy, cz = map(int, k.split(","))
                if (cx, cz) in cells and cy > ground.get((cx, cz), (-1, ""))[0]:
                    ground[cx, cz] = (cy, v)
        return ground

    def rises(ground):
        """Every place where a path goes up: the upper cell, with the ways that somebody comes up there."""
        up = {}
        for (cx, cz), (h, _) in ground.items():
            for dx, dz in WAYS.values():
                if ground.get((cx - dx, cz - dz), (-9, ""))[0] == h - 1:
                    up.setdefault((cx, cz), []).append((dx, dz))
        return up

    def stairs():
        return {tuple(int(n) for n in k.split(",")): v for k, v in s.host(f"cells {low} {high} {STAIR}").items()}

    def right(ground):
        """Each stair has its low side to a lower cell of the path. Nothing is above it."""
        up, wrong = rises(ground), []
        for (cx, cy, cz), code in stairs().items():
            way = WAYS[code.split("-")[2]]
            above = s.host(f"cells {cx},{cy + 1},{cz} {cx},{cy + 2},{cz}")
            if way not in up.get((cx, cz), []) or any(not v.startswith(("tallgrass", "snowlayer", "door")) for v in above.values()):
                wrong.append(((cx - MIDDLE, cy, cz - MIDDLE), code, up.get((cx, cz)), above))
        return wrong
    try:
        x, y, z = begin()
        low, high = f"{x - 48},{y - 24},{z - 48}", f"{x + 48},{y + 24},{z + 48}"
        wait(lambda: s.host("steps at"), 90, "the village to look at its paths", 2)
        before, had_flat = land(), set()
        up = rises(before)
        had_flat = {c for c in up if before[c][1].startswith(FLAT)}
        print(f"The paths have {len(before)} cells. At {len(up)} of them they go up. {len(had_flat)} of these have a flat stone piece now, and {sum(before[c][1] == EARTH for c in up)} bare earth.", flush=True)
        assert len(up) >= 4, "These paths are level, so this world shows nothing."
        if not had_flat:  # As the version before laid them.
            for c in [c for c in up if before[c][1] == EARTH][:2]:
                s.host(f"set game:stonepath-free {c[0]},{before[c][0]},{c[1]} {c[0]},{before[c][0]},{c[1]}")
                had_flat.add(c)
        lies = {c: s.host(f"chest {c}") for c in s.host(f"find {x - 12},{y - 4},{z - 12} {x + 12},{y + 6},{z + 12} chest-")}
        chest = max(lies, key=lambda c: sum(n for k, n in lies[c].items() if k.startswith(("log-", "flint", "stone-"))))
        for kind in ("drygrass", "soil-", "stick", "stone-"):
            s.host(f"take {chest} {kind}")
        s.host(f"fill {chest} stone-granite:64 stone-granite:64 soil-medium-none:32")
        had, blocks = goods(), Counter(s.host(f"tally {low} {high}"))
        print("Stones for them:", chest, s.host(f"chest {chest}"), flush=True)

        def even(when):
            now, there = goods(), Counter(s.host(f"tally {low} {high}"))
            count = lambda c, kind: sum(n for k, n in c.items() if k.startswith(kind))  # noqa: E731
            flat, steps = count(there, FLAT) - count(blocks, FLAT), count(there, STAIR) - count(blocks, STAIR)
            back = count(now, FLAT) - count(had, FLAT)  # Flat pieces that somebody took out.
            stones, soil = count(now, "stone-") - count(had, "stone-"), count(now, "soil-") - count(had, "soil-")
            made = flat + back + steps
            print(f"  {when}: {steps} stairs, {flat:+} flat pieces on the ground and {back:+} in chests and packs. Stones {stones}, soil {soil}, earth {count(now, EARTH) - count(had, EARTH):+}", flush=True)
            return stones >= -4 * made and soil >= -made
        wait(lambda: look() and len(stairs()) >= 2, 1800, "the first two stairs", 2)
        print(f"PASS after {time.monotonic() - began:.0f} s the first stairs lie there, and nobody told them to: {stairs()}", flush=True)
        s.stop()
        x, y, z = begin()
        assert even("After the end of the server in the middle of it"), "Something is gone."
        want = min(most, max(4, len(up) // 2))

        def supplied():
            """Which cells they pave first depends on where they walk. The stones may be gone before enough stairs lie there."""
            now = goods()
            if sum(n for k, n in now.items() if k.startswith("stone-")) < 32 and len(stairs()) < want and len(s.host(f"chest {chest}")) < 14:
                s.host(f"fill {chest} stone-granite:64 soil-medium-none:16")
                had["stone-granite"] += 64
                had["soil-medium-none"] += 16
                print("  They have used up the stones, and get 64 more", flush=True)
            return True
        wait(lambda: look() and supplied() and len(stairs()) >= want and not any("stone path" in (a or "") for a in told.values()), 2400, f"{want} stairs", 3)
        assert even("Then"), "Something is gone."
        ground = land()
        assert not (wrong := right(ground)), ("These face another way than the path.", wrong)
        kinds = Counter(v.split("-")[2] for v in stairs().values())
        print(f"PASS {len(stairs())} stairs, and each has its low side to the cell from which somebody comes up: {dict(kinds)}", flush=True)
        swapped = [c for c in had_flat if ground.get(c, (0, ""))[1].startswith(STAIR)]
        print(f"  {len(swapped)} of {len(had_flat)} flat pieces at such a place made room for a stair", flush=True)
        assert swapped, "No flat piece made room."
        print("PASS a flat piece from before makes room for a stair, and nothing is gone", flush=True)
        # They walk over them.
        lie, over, end = {(c[0], c[2]) for c in stairs()}, Counter(), time.monotonic() + 900
        while time.monotonic() < end and len(over) < min(3, len(lie)):
            for name, track in s.host("trace").items():
                for t, px, pz in track:
                    if (int(px), int(pz)) in lie:
                        over[int(px) - MIDDLE, int(pz) - MIDDLE] += 1
            look()
            time.sleep(1)
        assert len(over) >= min(3, len(lie)), ("Nobody walks over them.", over)
        print(f"PASS they walk over them: {dict(over)}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world with a camp on uneven ground.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 8)

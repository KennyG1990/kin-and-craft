"""#524: a community that lives by itself puts a wall with a gate around its houses.

    python -B tests/live/walls.py <engine folder> <saved world> [pieces | whole | full] [fine]

Nobody asks for it. Everybody needs a roof first, and six people have to live there. Here it is as many as there are. Once they want it the trial lays logs into the chest of the builder, so that
it does not have to wait for trees, and watches until so many pieces stand (3). The gate is the first one. With "full" nobody new can come and one bed is
free, and they still want a wall (#676). With "whole" the server puts up
all of it as they have drawn it. Then the wood cutter has to go out and in through the gate, and a guard goes around on it.
With "fine" they think that a forest stands around them, and build a wall out of the pieces of a kit (#540). Without it, it is a bank of earth with trunks in it.
"""
from pathlib import Path
import json
import re
import shutil
import sqlite3
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/walls", 48022


def trunk_of(folder, at, which="Trunk"):
    """The chest of the builder in that camp, out of the saved world, or with "Heap" the one for what they find."""
    world = next((folder / "Saves").glob("*.vcdbs"))
    with sqlite3.connect(f"file:{world.as_posix()}?mode=ro", uri=True) as db:
        data = db.execute("select data from gamedata").fetchone()[0].decode("latin1")
    camps_ = json.JSONDecoder().raw_decode(data, data.index('{"Places":['))[0]["Places"]
    camp = min(camps_, key=lambda c: abs(c["At"]["X"] - at[0]) + abs(c["At"]["Z"] - at[2]))
    return "{X},{Y},{Z}".format(**camp[which])


def round_it(s, at, near_, look, began):
    """The wall stands. Who goes out goes through the gate, and the guard goes along on it."""
    x, y, z = at
    ring = s.host("ring")
    line = {(a, c) for a, c in ring["Columns"]}
    gate = ring["Gate"]
    inside, todo = {(x, z)}, [(x, z)]
    while todo:
        a, b = todo.pop()
        for c in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
            if c not in line and c not in inside:
                assert abs(c[0] - x) < 80 and abs(c[1] - z) < 80, f"The line is open near {c}"
                inside.add(c)
                todo.append(c)
    walk = [w[len(w) // 6 * 3:][:3] for w in ring["Walk"] if w]
    print(f"PASS the whole wall stands ({ring['Kit'] or 'bank of earth'}): {len(ring['Trunks'])} logs, {len(ring['Walk'])} pieces, {len(inside)} blocks of land within, the gate at {gate}", flush=True)
    s.host(f"chests {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}")
    print("  the round of the guard, and what is there:", s.host("beat"), flush=True)
    was, trips, been, through = {}, [], set(), {}
    end = time.time() + 2400
    while time.time() < end:
        for n, p in look().items():
            here = (int(p["X"] // 1), int(p["Z"] // 1))
            if p["Now"]["trade"] == "Guard":
                for k, (a, b, c) in enumerate(walk):
                    if abs(a + .5 - p["X"]) < 2 and abs(c + .5 - p["Z"]) < 2 and abs(b - p["Y"]) < 1.2 and k not in been:
                        been.add(k)
                        print(f"  {time.time() - began:5.0f} s  {n} is on the wall at piece {k}, {len(been)} of {len(walk)}: {p['Now']['activity']}", flush=True)
            if here in line:
                through[n] = min(abs(a - here[0]) + abs(c - here[1]) for a, _, c in gate) < 2 and p["Y"] < gate[0][1] + .6
                continue
            now = here in inside
            if n in was and was[n][0] != now:
                off = min(abs(a - p["X"] + .5) + abs(c - p["Z"] + .5) for a, _, c in gate)
                trips.append((n, "in" if now else "out", round(off)))
                way = min(abs(a - was[n][1][0]) + abs(c - was[n][1][1]) for a, _, c in gate) + off
                print(f"  {time.time() - began:5.0f} s  {n} goes {'in' if now else 'out'}, {off:.0f} blocks from the gate: {p['Now']['activity']}", flush=True)
                # Between two looks somebody goes on for ten blocks, and further when the computer is busy. The way through the gate fits into that time.
                assert through.get(n) or off < 9 or way < 5 * (time.time() - was[n][2]) + 6, f"{n} gets over the wall at {here}: {was[n]} -> {p}"
            was[n] = (now, here, time.time())
            through.pop(n, None)
        done = {n for n, way, _ in trips if way == "out"} & {n for n, way, _ in trips if way == "in"}
        if done and len(been) * 3 >= len(walk) * 2:
            break
        time.sleep(.7)
    assert done, f"Nobody went out and came back: {trips}"
    print(f"PASS out and in through the gate: {sorted(done)}, {len(trips)} times, and nobody over the wall", flush=True)
    assert len(been) * 3 >= len(walk) * 2, f"The guard was at {len(been)} of {len(walk)} pieces only."
    print(f"PASS the guard went along on the wall, at {len(been)} of {len(walk)} pieces", flush=True)
    mended(s, at, ring, look, began)


def mended(s, at, ring, look, began):
    """Somebody takes a few logs and some earth out of the wall, and leaves the gate open. Nobody is told (#538)."""
    x, y, z = at
    box = f"{x - 64},{y - 40},{z - 64} {x + 64},{y + 40},{z + 64}"
    logs = sorted(map(tuple, ring["Trunks"]))
    far = max(logs, key=lambda t: min(abs(t[0] - a) + abs(t[2] - c) for a, _, c in ring["Gate"]))
    gone = [t for t in logs if abs(t[0] - far[0]) + abs(t[2] - far[2]) <= 2]
    for t in gone:
        s.host("set air {0},{1},{2} {0},{1},{2}".format(*t))
    s.host("stuff {} 4 log-placed-birch-ud:32".format(trunk_of(s.data, at)))
    leaves = {f"{a},{b},{c}" for a, b, c in ring["Gate"]}

    def state():
        return {p: code for p, code in s.host(f"cells {box} roughhewnfencegate").items() if p in leaves}
    for p, code in state().items():
        assert "closed" in code, (p, code)
        s.host(f"set {code.replace('closed', 'opened')} {p} {p}")
    assert (state() or ring["Kit"]) and all("opened" in code for code in state().values()), state() # A gatehouse has doors.
    print(f"  {time.time() - began:5.0f} s  {len(gone)} logs are gone at {far}, and the gate stands open", flush=True)

    def shut():
        look()
        return all("closed" in code for code in state().values())
    wait(shut, 900, "somebody to shut the gate", 2)
    print(f"PASS after {time.time() - began:.0f} s somebody has shut the gate", flush=True)

    def whole():
        look()
        return all(s.host("cells {0},{1},{2} {0},{1},{2}".format(*t)) for t in gone)
    wait(whole, 3600, "the logs to be back", 5)
    assert "mends the wall at" in s.text()
    print(f"PASS after {time.time() - began:.0f} s the {len(gone)} logs are back, and nobody has asked for it", flush=True)


def pieces_of(folder):
    """How many pieces of a wall they have begun in that saved world."""
    world = next((Path(folder) / "Saves").glob("*.vcdbs"))
    with sqlite3.connect(f"file:{world.as_posix()}?mode=ro", uri=True) as db:
        data = db.execute("select data from gamedata").fetchone()[0].decode("latin1")
    return len(set(re.findall(r'"Id":"([0-9a-f]{32})","Plan":"wall', data)))


def main(engine, saved, pieces=3, fine=False):
    full = pieces == "full"
    already = 0 if pieces == "whole" else pieces_of(saved)
    s = Wild(engine, ROOT / f"run/walls{'-whole' if pieces == 'whole' else '-full' if full else ''}{'-fine' if fine else ''}", PORT + (pieces == "whole") * 4 + full * 176 + fine * 100)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false}' if full else '{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        s.host("peace")
        s.host("rain 0")
        s.host("protects 2")
        s.host(f"forest {1000 if fine else 0}")
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        began, told, seen, trunk = time.time(), {}, 0, trunk_of(Path(saved), (x, y, z))
        print("  they are", sorted((p["Name"], p["Now"]["trade"]) for p in near(s, at)), "with their chest at", trunk, flush=True)

        def look():
            nonlocal seen
            s.host(f"calm {x},{z} 100")
            now = {p["Name"]: p for p in near(s, at)}
            for n, p in now.items():
                if p["Now"]["trade"] == "Builder" and told.get(n) != p["Now"]["activity"]:
                    told[n] = p["Now"]["activity"]
                    print(f"  {time.time() - began:5.0f} s  {n}: {told[n]} {p['Pack'] or ''}", flush=True)
            lines = [l.split("] ", 1)[-1].strip() for l in s.text().splitlines() if "Village: " in l]
            for l in lines[seen:]:
                print(f"  {time.time() - began:5.0f} s  * {l[:200]}", flush=True)
            seen = len(lines)
            s.healthy()
            return now

        # For a bank of earth the logs lie with the wood cutter, and nobody puts any into the chest of the builder.
        box = f"{x - 64},{y - 40},{z - 64} {x + 64},{y + 40},{z + 64}"
        others = [c for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-") if c != trunk]
        store = max(others, key=lambda c: sum(n for k, n in s.host(f"chest {c}").items() if k.startswith("log-"))) if fine else trunk
        pressed = lambda: sum(v == "packeddirt" for v in s.host(f"cells {box} packeddirt").values())  # Not the earth of their paths.
        stakes = lambda: len(s.host(f"cells {box} log-placed-"))
        lay, stood = pressed(), stakes()

        def stock():
            has = s.host(f"chest {store}")
            if has.get("log-placed-birch-ud", 0) < 16:
                s.host(f"stuff {store} 3 log-placed-birch-ud:32")
            if fine and has.get("drygrass", 0) < 32:
                s.host(f"stuff {store} 3 drygrass:64")

        again = 0

        def wanted():
            nonlocal again
            look()
            if pieces == "whole" and s.text().count(" draws its wall again") > again: # Something new was planned meanwhile.
                again += 1
                s.host("line")
            return " wants a wall" in s.text() or " has no line for a wall" in s.text()
        if pieces == "whole":
            print("  asked", s.host("line"), flush=True)
        if already:
            print(f"  they go on with piece {already} of their wall", flush=True)
        else:
            wait(wanted, 3000, "them to want a wall", 3)
            assert " wants a wall" in s.text(), re.findall(r"has no line for a wall.*", s.text())
            assert (" wants a wall (" in s.text()) == fine, re.findall(r"wants a wall.*|cannot have the wall.*", s.text())
            print(f"PASS after {time.time() - began:.0f} s they want a wall{'' if pieces == 'whole' else ', and nobody has asked them'}", flush=True)

        if pieces == "whole":
            round_it(s, (x, y, z), near, look, began)
            pieces = 0

        if full:
            pieces = 0

        def begun():
            look()
            stock()
            return already + len(re.findall(r"begins piece \d+ of \d+ of the wall", s.text()))
        for n in range(max(1, already), pieces + 1):
            wait(lambda: begun() > n, 3600, f"piece {n} to stand", 3)
            print(f"PASS piece {n} stands after {time.time() - began:.0f} s", flush=True)
        if fine and pieces:
            # Where the line runs aslant a hill fort is a row of trunks, without a bank.
            assert pressed() > lay + 12 or stakes() > stood + 12, f"Neither earth nor trunks: {lay} -> {pressed()}, {stood} -> {stakes()}"
            print(f"PASS {pressed() - lay} blocks of earth and {stakes() - stood} logs are in the new pieces", flush=True)
        s.do("autosavenow", "")
        time.sleep(5)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit("Give the folder that holds SocietySim.Cli.dll and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(a if a in ("whole", "full") else int(a) for a in sys.argv[3:4] if a != "fine"), fine="fine" in sys.argv[3:])

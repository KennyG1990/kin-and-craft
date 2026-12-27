"""#627: a community builds a gatehouse with a draw gate, and works it.

    python -B tests/live/gatehouse.py <engine folder> <saved world> [--resume59]

Use --resume59 with a copy of Duckcrest's existing 59-section save including ModData.
It checks every section for completion after the gate trial. Never prebuild the wall.

Reeds have to grow near that community. A gate takes thirty of them, and where fewer grow the trial plants more next to those. They think that a forest stands around them, and logs and dry grass lie with the wood cutter. Nobody tells them to build a wall, to cut reeds, to twist rope or
to make a winch. When the bars hang, somebody brings them up by day, and in the evening the gate is shut and barred. In the morning it goes up again, and the builder does not miss a single bar.
"""
from pathlib import Path
from uuid import uuid4
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
from walls import trunk_of

HOME, PORT = ROOT / "run/gatehouse", 48174


def plant(s, x, y, z, enough=45):
    """More reeds next to those that grow there, where the ground is free. Returns how many stand there then."""
    grows = lambda: [tuple(map(int, p.split(","))) for p in s.host(f"cells {x - 38},{y - 20},{z - 38} {x + 38},{y + 20},{z + 38} tallplant-coopersreed")]  # noqa: E731
    there = grows()
    assert there, "No reeds grow near this community"
    print(f"  {len(there)} reeds grow there", flush=True)
    for rx, ry, rz in list(there):
        ground = {tuple(map(int, p.split(","))): code for p, code in s.host(f"cells {rx - 8},{ry - 3},{rz - 8} {rx + 8},{ry + 5},{rz + 8}").items()}
        for (a, b, c), code in ground.items():
            if len(there) >= enough:
                break
            if re.match("soil-|forestfloor-", code) and re.match("tallgrass|flower-|fern-", ground.get((a, b + 1, c), "tallgrass")) and abs(a - x) < 38 and abs(c - z) < 38 and b < ry + 5:
                s.host(f"set tallplant-coopersreed-land-normal-free {a},{b + 1},{c} {a},{b + 1},{c}")
                there.append((a, b + 1, c))
    stand = len(grows())
    assert stand >= enough, f"Only {stand} reeds stand there, so they would build a gatehouse with doors"
    return stand


def drawgate(ring):
    # #719. Gate includes pedestrian doors elsewhere in the wall. Only bars move with the winch.
    gate = sorted(map(tuple, ring["Bars"]))
    assert gate, ("This gatehouse has doors", ring["Gate"])
    xs, ys, zs = (sorted(set(axis)) for axis in zip(*gate))
    assert len(ys) >= 3 and min(len(xs), len(zs)) == 1 and max(len(xs), len(zs)) >= 2, gate
    assert all(axis[-1] - axis[0] + 1 == len(axis) for axis in (xs, ys, zs)), gate
    assert gate == [(x, y, z) for x in xs for y in ys for z in zs], gate
    return gate, len(ys)


def supply(s, store, setup=False):
    # #726. A treeless camp needs at least 48 logs to start another section.
    # Resize legacy fixture stacks once. Later deliveries must survive a refill.
    limits = s.host(f"wallstock {store}" + (" setup" if setup else ""))
    assert limits["Free"] >= 3, limits
    print("Gatehouse supplies", store, limits, flush=True)


def main(engine, saved, resume=False):
    home = HOME.with_name("gatehouse-" + uuid4().hex[:10])
    print("Trial in", home, flush=True)
    s = Wild(engine, home, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        s.host("peace")
        s.host("rain 0")
        s.host("protects 2")
        s.host("forest 1000")
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        if resume:
            assert at == (321, 118, -561) and s.host("ring progress")["Count"] == 59
        else:
            print(f"  {plant(s, x, y, z)} reeds stand there now", flush=True)
        box = f"{x - 64},{y - 40},{z - 64} {x + 64},{y + 40},{z + 64}"
        trunk = trunk_of(Path(saved), (x, y, z))
        chests = [c for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-") if c != trunk]
        store = max(chests, key=lambda c: sum(n for k, n in s.host(f"chest {c}").items() if k.startswith("log-")))
        if resume:
            for at_ in [trunk, *chests]:
                stock = s.host(f"chest {at_}")
                print("Initial stock", at_, {k: n for k, n in stock.items() if k.startswith(("log-", "saw-"))}, flush=True)
            supply(s, store, setup=True)
        began, told, seen = time.monotonic(), {}, 0
        since = lambda: round(time.monotonic() - began)  # noqa: E731
        hour = lambda: s.host("arrivals")[0]["Now"] % 24  # noqa: E731
        bars = lambda: s.host(f"cells {box} gatebars")  # noqa: E731
        said = r"reed|papyrus|rope|bar|winch|gate"

        def look():
            nonlocal seen
            s.host(f"calm {x},{z} 100")
            has = s.host(f"chest {store}")
            if resume:
                if has.get("log-placed-birch-ud", 0) < 48 or has.get("drygrass", 0) < 32:
                    supply(s, store)
            else:
                if has.get("log-placed-birch-ud", 0) < 16:
                    s.host(f"stuff {store} 3 log-placed-birch-ud:32")
                if has.get("drygrass", 0) < 32:
                    s.host(f"stuff {store} 3 drygrass:64")
            for p in near(s, at):
                does = p["Now"]["activity"] or ""
                if told.get(p["Name"]) != does and (p["Now"]["trade"] == "Builder" or re.search(said, does)):
                    print(f"  {since():5d} s  {hour():4.1f} h  {p['Name']} ({p['Now']['trade']}): {does[:130]} {p['Pack'] or ''}", flush=True)
                told[p["Name"]] = does
            lines = [l.split("] ", 1)[-1].strip() for l in s.text().splitlines() if "Village: " in l]
            for l in lines[seen:]:
                print(f"  {since():5d} s  * {l[:220]}", flush=True)
            seen = len(lines)
            # A builder who finds no way to the next part says so, and tries again. It must stay rare, and the wall has to go on.
            gave = len(re.findall("suspended: I cannot get to the next", s.text()))
            assert gave <= 6, f"They gave up at a part {gave} times"
            s.healthy("I cannot get to the next")
            return True
        if not resume:
            wait(lambda: look() and (" wants a wall" in s.text() or " has no line for a wall" in s.text()), 3000, "them to want a wall", 3)
            assert " wants a wall (" in s.text(), re.findall(r"wants a wall.*|has no line for a wall.*|cannot have the wall.*", s.text())
        ring = s.host("ring where")
        gate, rows = drawgate(ring)
        reeds = f"cells {x - 38},{y - 20},{z - 38} {x + 38},{y + 20},{z + 38} tallplant-coopersreed"
        plants = s.host(reeds)
        if resume:
            # #727. Each replay breaks another bar. Restore the fixture's previously
            # cut crop in place. Villagers must still harvest, craft and install it.
            cut = [at_ for at_, code in plants.items() if code == "tallplant-coopersreed-land-harvested-free"]
            for at_ in cut:
                s.host(f"set tallplant-coopersreed-land-normal-free {at_} {at_}")
            print("Restored", len(cut), "harvested reed plants in this copy", flush=True)
            plants = s.host(reeds)
            assert all(plants.get(at_) == "tallplant-coopersreed-land-normal-free" for at_ in cut)
        stand = sum("-normal-" in code for code in plants.values())
        print(f"  {stand} reeds stand there now. " + "; ".join(re.findall(r"thinks of a wall with.*", (s.data / "Logs/server-debug.log").read_text("utf-8", "replace"))), flush=True)
        print(f"PASS after {since()} s they want a wall ({ring['Kit']}) with a draw gate of {len(gate)} bars", flush=True)

        reels = lambda: s.host(f"cells {box} gatewinch")  # noqa: E731
        wait(lambda: look() and len(reels()) == 1 and len(bars()) >= len(gate), 7200, "the bars and the winch to stand", 3)
        winch = next(iter(reels()))
        know = lambda: s.host(f"winch {winch}")  # noqa: E731
        print(f"PASS after {since()} s, at {hour():.1f} h, {len(gate)} bars hang, and the winch stands at {winch}", flush=True)
        if not 7 < hour() < 18:
            s.do("time set 8", "time set")
        wait(lambda: look() and know()["Up"], 600, "somebody to open the gate", 1)
        cells = {tuple(map(int, c.split(","))) for c in bars()}
        assert cells == {(a, b + rows, c) for a, b, c in gate}, (cells, gate)
        print(f"PASS after {since()} s somebody has found the gate and brought it up", flush=True)
        # The builder looks at the piece again and again, while the bars hang above the places where they put them.
        end = time.monotonic() + 240
        while time.monotonic() < end:
            look()
            assert len([c for c, k in bars().items() if "head" not in k]) == len(gate), bars()
            time.sleep(3)
        assert "mends the wall at" not in s.text(), re.findall(r"Village: .* mends the wall.*", s.text())
        print(f"PASS after {since()} s nobody misses a bar while the gate is up", flush=True)
        # #664. One bar is gone. The rest comes down, somebody puts a new one in, and the gate goes up again.
        hole = sorted(c for c, k in bars().items() if "head" not in k)[len(gate) // 2]
        s.host(f"set air {hole} {hole}")
        wait(lambda: look() and know()["Raised"] == 0, 60, "the rest of the gate to come down", 1)
        print(f"PASS after {since()} s without the bar at {hole} the rest of the gate has come down", flush=True)
        wait(lambda: look() and len(bars()) == len(gate) and "mends the wall at" in s.text(), 3600, "somebody to put a new bar in", 3)
        assert re.search(r"mends the wall at .*, where 1 parts are gone", s.text()), re.findall(r"Village: .* mends the wall.*", s.text())
        print(f"PASS after {since()} s, at {hour():.1f} h, exactly that bar is there again", flush=True)
        if not 7 < hour() < 18:
            s.do("time set 8", "time set")
        wait(lambda: look() and know()["Up"], 900, "the gate to go up again", 1)
        assert len([c for c, k in bars().items() if "head" not in k]) == len(gate), bars()
        print(f"PASS after {since()} s it is up again, with all of its bars", flush=True)
        s.do("time set 19:30", "time set")
        wait(lambda: look() and know()["Barred"], 1200, "them to bar the gate in the evening", 1)
        print(f"PASS after {since()} s, at {hour():.1f} h, it is shut and barred", flush=True)
        s.do("time set 5:48", "time set")
        wait(lambda: look() and know()["Up"], 900, "them to open it in the morning", 1)
        print(f"PASS after {since()} s, at {hour():.1f} h, it is open again", flush=True)
        if resume:
            def complete():
                look()
                progress = s.host("ring progress")
                assert progress["Count"] == 59
                return sorted(progress["Done"]) == list(range(1, 60))
            wait(complete, 7200, "all 59 sections to be finished", 3)
            print("PASS all 59 sections finished", flush=True)
        s.do("autosavenow", "")
        time.sleep(5)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3 and not (len(sys.argv) == 4 and sys.argv[3] == "--resume59"):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2], len(sys.argv) == 4)

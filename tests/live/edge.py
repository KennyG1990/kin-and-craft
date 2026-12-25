"""Live trial: a builder who stands at the edge of their square still gets on with the house (#371).

    python -B tests/live/edge.py <folder with SocietySim.Cli.dll> [<folder with Saves and ModData> [player]]

A camp builds its first house, or goes on with the one of a saved world. Whenever the next part goes right beside the builder, they are put to
that edge of the square that they stand on, so that a shoulder reaches to where it goes. A walk can end like that.

With "player" somebody in creative mode stands where a part of the wall goes, and does not move. The builder waits for them once, and
then builds around them (#373).
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/edge", 47892
WAY = "is in the way of the"


def main(engine, saved=None, player=None):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 6, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData") if saved else ():
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 7", "time set")
        for n in range(6):
            at, _ = wait(lambda: len(c := camps(s)) > n and c, 400, "a place", 3)[n]
            visit(s, at)
            settled(s, at)
            x, z = MIDDLE + at[0], MIDDLE + at[2]
            if not saved:
                break
            time.sleep(45)  # They look around first after a start of the server.
            if s.host(f"foothold {x},{z}") not in ("nobody builds", "no house"):
                break
        else:
            raise AssertionError("Nobody builds.")
        def builder():
            return next((p for p in near(s, at) if (p["Now"]["activity"] or "").startswith(("Building the house", "Waiting for room"))), None)

        def pack(i):
            return sum(s.host("there " + i)["Pack"].values())
        wait(builder, 600, "somebody to build", 2)
        if player:  # They stand in the wall already.
            s.host(f"mode {FOUNDER} Creative")
            began, put, told, waits, last = time.time(), 0, None, 0, None
            while put < 25 and time.time() - began < 400:
                s.host(f"calm {x},{z} 100")
                p = builder()
                now = pack(p["Id"]) if p else None
                put, told = put + max(0, (told or now or 0) - (now or 0)) if p else put, now
                does = p and p["Now"]["activity"]
                waits += does != last and does == "Waiting for room to build"
                last = does
                time.sleep(.3)
            took = time.time() - began
            assert waits and put >= 25 and took < 150, f"{put} parts in {took:.0f} s, and they waited {waits} times"
            s.healthy()
            print(f"PASS somebody stood in the way, and they put down {put} parts within {took:.0f} s and waited {waits} times", flush=True)
            return
        s.host(f"move {FOUNDER} {x},{at[1] + 50},{z}")  # Out of the way.
        began, put, told, shown, builds = time.time(), 0, None, None, time.time()
        # Until the house stands. The next part is seldom right beside them, so that happens a few times only.
        while ((moved := s.host("lean")) < 15 or put < 40) and time.time() - builds < 60 and time.time() - began < 1500:
            s.host(f"calm {x},{z} 100")
            text = [line for line in s.text().splitlines() if WAY in line and "HOST" not in line]
            assert not text, (f"after {time.time() - began:.0f} s, {moved} times at an edge and {put} parts", text[:2])
            if not (p := builder()):
                told = None
                time.sleep(1)
                continue
            builds = time.time()
            now = pack(p["Id"])
            put, told = put + max(0, (told or now) - now), now
            if (line := f"{moved} times at an edge") != shown:
                shown = line
                print(f"  {time.time() - began:4.0f} s  {p['Name']}: {line}, {put} parts", flush=True)
            time.sleep(.3)
        assert moved and put >= 40, (moved, put)
        s.healthy()
        print(f"PASS the builder was put to an edge {moved} times within {time.time() - began:.0f} s, and put down {put} parts", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

"""Live trial: a child whose parents both die is taken in, and tells it as a grown-up (#462, #463).

    python -B tests/live/adoption.py <folder with SocietySim.Cli.dll>

A couple has a child, and two others live in the village. Both parents die on one day. Nobody has to take the child in, but each day
fewer reasons are enough. Whoever does it comes to the child from then on, also after a restart. The log says all of this once. When the
child is grown up its story and its sheet name its parents and whoever took it in.
"""
import json
from pathlib import Path
import re
import sys
import time

from families import HUTS, Hamlet
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/adoption", 47964
PEOPLE = [("pia", "cook"), ("bram", "cook"), ("greta", "baker"), ("otto", "baker")]


def main(engine):
    s = Hamlet(engine, HOME, PORT)
    settings = dict(Villages=0, Newcomers=False, MostVillagers=12, DaysToBirth=3, DaysToGrowUp=12)
    (s.data / "ModConfig/villagers.json").write_text(json.dumps(settings), "utf-8")

    def everybody():
        s.healthy()
        return {p["Name"]: p for p in s.host("people")}

    def again():
        s.healthy(); s.stop(); s.start(); s.join(FOUNDER, (512030, 3, 512026))
        s.host("rain 0")
        wait(lambda: name in everybody(), 60, "the child to be there again", 1)

    try:
        s.start()
        s.join(FOUNDER, (512030, 3, 512024), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 9", "time set")
        s.host("peace"); s.host("rain 0")
        s.do("villagepact found Trial", "Founded Trial.")
        s.do("villagepact keep 0", "The village keeps")
        ids = {}
        for n, (kind, duty) in enumerate(PEOPLE):
            x, z = HUTS[n // 2]
            if n % 2 == 0:
                s.hut(x, z)
                s.hut(x, z + 32)  # Two more beds.
            ids[kind] = s.hire(kind, duty, x, z, x + 1 + 2 * (n % 2))
        s.host(f"move {FOUNDER} 512030,3,512026", 60)
        s.host(f"wed {ids['pia']} {ids['bram']} 1.5")
        s.do("time calendarspeedmul 1", "1")  # An hour is a minute.
        baby = wait(lambda: next((p for p in everybody().values() if p["Kind"].startswith("baby-")), None), 300, "the birth", 2)
        name = baby["Name"]
        print(f"PASS {name} was born: {baby['Now']['story']}", flush=True)
        s.do("time set 9", "time set")
        for kind in ("pia", "bram"):
            s.host(f"hurt {ids[kind]} 999")
        gone = float(s.host("hour"))

        def taken():
            everybody()
            return re.search(r"Village: (\w+) in \w+ takes in " + name + r", whose parents are gone: ([^.\n]*)\.", s.text())
        found = None
        for day in range(6):
            try:
                found = wait(taken, 90, "somebody to take the child in", 1)
                break
            except TimeoutError:
                s.healthy()
                print(f"  After {(float(s.host('hour')) - gone) / 24:.1f} days nobody wants to.", flush=True)
                s.do("time add 1 days", "")
        assert found, "Nobody ever took the child in."
        by = found[1]
        asked, told = s.text().count(f"{name} in Trial has nobody left who looks after it"), s.text().count(f"takes in {name}")
        assert (asked, told) == (1, 1), ("The log says it more than once.", asked, told)
        assert "Pia" in found[2] and "Bram" in found[2], found[0]
        print(f"PASS {by} takes {name} in {(float(s.host('hour')) - gone) / 24:.1f} days after both parents died, and the log says so once", flush=True)

        def visited():
            return (everybody()[by]["Now"]["activity"] or "") == f"Sitting with {name}"
        s.do("time set 9", "time set")
        wait(visited, 600, f"{by} to sit with {name}", 1)
        again()
        s.do("time set 9", "time set")
        wait(visited, 600, f"{by} to sit with {name} after a restart", 1)
        print(f"PASS {by} sits with {name}, also after a restart", flush=True)

        def about(p):
            print(f"  {p['Kind']}: {p['Now']['story']} | {p['Now']['family']}", flush=True)
            return p["Now"]["story"] + " " + (p["Now"]["family"] or "")
        for days, kind in ((3, "child-small"), (3, "child-older"), (7, "resident-")):
            s.do(f"time add {days} days", "")
            now = wait(lambda: (p := everybody().get(name)) and p["Kind"].startswith(kind) and p, 180, f"{name} to be {kind}", 2)
            text = about(now)
            assert "Pia" in text and "Bram" in text and f"{by} took me in" in text, text
        again()
        text = about(everybody()[name])
        assert "Pia" in text and "Bram" in text and f"{by} took me in" in text, text
        print(f"PASS {name} is grown up and tells who the parents were and who took it in, also after a restart: {text}", flush=True)
        # #494. None of them has ever carried anything, and that must not matter when they die.
        for p in everybody().values():
            s.host(f"hurt {p['Id']} 999")
        time.sleep(3)
        s.healthy()
        print("PASS they die without an error", flush=True)
        s.stop()
    except BaseException:
        s.kill()
        raise
    print("PASS a child that was taken in", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll.")
    main(Path(sys.argv[1]))

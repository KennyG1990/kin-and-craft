"""Live trial: what children need, and how their childhood shows later (#461, #463).

    python -B tests/live/childhood.py <folder with SocietySim.Cli.dll>

Two couples have a child each in the same hour. What the babies need goes down, and up again when somebody was with them. Two days
later both children walk. They play together, and the numbers are the same after a restart. When they are older nobody comes to feed them
any more: they go to somebody when they are hungry. Then all the grown-ups die. The children have each other, but nothing to eat, and
their sheets say so. Grown up they tell it.
"""
import json
from pathlib import Path
import re
import sys
import time

from families import HUTS, Hamlet
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/childhood", 47962
PEOPLE = [("pia", "cook"), ("bram", "cook"), ("greta", "baker"), ("otto", "baker")]


def main(engine):
    s = Hamlet(engine, HOME, PORT)
    settings = dict(Villages=0, Newcomers=False, MostVillagers=12, DaysToBirth=3, DaysToGrowUp=8)
    (s.data / "ModConfig/villagers.json").write_text(json.dumps(settings), "utf-8")

    def children():
        """The three numbers of each child, by name."""
        s.healthy()
        found = {p["Name"]: p for p in s.host("people") if p["Kind"].startswith(("baby-", "child-"))}
        return {n: ([float(x) for x in (p["Now"]["needs"] or "100 100 100").split()], p) for n, p in found.items()}

    def again():
        s.healthy(); s.stop(); s.start(); s.join(FOUNDER, (512030, 3, 512026))
        wait(lambda: len(children()) == 2, 60, "the children to be there again", 1)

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
        s.host(f"move {FOUNDER} 512030,3,512026", 60)  # Not so close that the player is company for them.
        s.host(f"wed {ids['pia']} {ids['bram']} 1.5"); s.host(f"wed {ids['greta']} {ids['otto']} 1.5")
        s.do("time calendarspeedmul 1", "1")  # An hour is a minute.
        wait(lambda: len(children()) == 2, 300, "both births", 2)
        names = list(children())
        print("PASS two children were born:", names, flush=True)

        low, high, before, end = {}, {}, {}, time.monotonic() + 420
        while time.monotonic() < end and len(high) < 2:
            for name, (now, p) in children().items():
                was = before.get(name, now)
                before[name] = now
                if now[0] < min(was[0], 95):
                    low[name] = now
                if name in low and now[0] > was[0] + 2:
                    high.setdefault(name, (was, now))
            time.sleep(1)
        assert set(high) == set(names), (low, high)
        for name, (was, now) in high.items():
            print(f"PASS {name} had {was} of food, company and play, and after a visit {now}", flush=True)

        s.do("time add 2 days", "")
        wait(lambda: all(p["Kind"].startswith("child-small") for _, p in children().values()), 90, "both to walk", 1)
        s.do("time set 12", "time set")
        wait(lambda: all(p["Now"]["activity"] != "Sleeping" for _, p in children().values()), 90, "both to be awake", 1)
        does, best, before, end = {n: set() for n in names}, {n: 0 for n in names}, children(), time.monotonic() + 400
        start = {n: v[0] for n, v in before.items()}
        while time.monotonic() < end:
            now = children()
            for name, (needs, p) in now.items():
                does[name].add(p["Now"]["activity"])
                best[name] = max(best[name], needs[2] - before[name][0][2])
            before = now
            time.sleep(6)
        together = {n: [a for a in d if a and a.startswith("Playing with ")] for n, d in does.items()}
        print(f"  From {start} to { {n: v[0] for n, v in before.items()} }. In six seconds at most {best} more play. They did: {does}", flush=True)
        assert any(together.values()), does
        assert max(best.values()) > 1, ("It does not do them any good.", best)
        print(f"PASS they play together: {together}", flush=True)

        kept = {n: v[0] for n, v in children().items()}
        again()
        now = {n: v[0] for n, v in children().items()}
        assert all(abs(a - b) < 6 for n in names for a, b in zip(kept[n], now[n])), (kept, now)
        print(f"PASS the numbers are the same after a restart: {kept} and {now}", flush=True)

        s.do("time add 2 days", "")
        wait(lambda: all(p["Kind"].startswith("child-older") for _, p in children().values()), 90, "both to be older", 1)
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 3", "3")
        asked, fed = set(), set()

        def hungry():
            for n, (needs, p) in children().items():
                if (p["Now"]["activity"] or "").endswith("for something to eat"):
                    asked.add(n)
                elif n in asked and needs[0] > 80:
                    fed.add(n)
            return len(fed) == 2
        wait(hungry, 600, "both to ask for something to eat, and to get it", .5)
        print("PASS older children go to somebody when they are hungry, and get something", flush=True)

        # Nobody is left who could feed them.
        s.do("time calendarspeedmul 1", "1")
        s.do("time set 7", "time set")
        for p in s.host("people"):
            if p["Kind"].startswith("resident-"):
                s.host(f"hurt {p['Id']} 999")
        s.do("time calendarspeedmul 6", "6")
        wait(lambda: all(needs[0] < 35 for needs, _ in children().values()), 600, "the children to be hungry", 2)
        s.do("time calendarspeedmul 1", "1")
        print(f"PASS without anybody who feeds them they are hungry: { {n: v[0] for n, v in children().items()} }", flush=True)

        s.do("time add 7 days", "")
        grown = wait(lambda: (found := [p for p in s.host("people") if p["Name"] in names and p["Kind"].startswith("resident-")]) and len(found) == 2 and found, 180, "both to grow up", 2)
        assert all("I grew up without my parents." in p["Now"]["story"] for p in grown), [p["Now"]["story"] for p in grown]
        for p in grown:
            print(f"PASS {p['Name']} is grown up: {p['Now']['story']} {p['Now']['family']} ({p['Who'].split(' ')[1]})", flush=True)
        s.healthy()
        s.stop()
    except BaseException:
        s.kill()
        raise
    print("PASS two childhoods", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll.")
    main(Path(sys.argv[1]))

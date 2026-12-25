"""Live trial: a house that somebody leaves goes to whoever needs it (#453).

    python -B tests/live/homes.py <folder with SocietySim.Cli.dll> <saved world>

In the saved world everybody of a camp sleeps in a house. A woman and a man from two houses become a couple. They move together, whoever is
no part of the family leaves for another bed when there is one, and nobody moves back and forth. Then somebody new comes to the village and
gets a bed where no family lives.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/homes", 47931


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time calendarspeedmul 0.5", "0.5")
        s.do("time set 8", "time set")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        village = near(s, at)[0]["Village"]
        assert village

        def houses():
            """Who sleeps in which house, and how many beds are free in each of them."""
            beds = {tuple(int(n) for n in k.split(",")): h for v in s.host("homes") for k, h in v["Beds"].items()}
            here, free = {}, dict.fromkeys(beds.values(), 0)
            for p in near(s, at):
                here[p["Name"]] = 0  # On the way to another bed.
                if p["Home"]:
                    x, y, z = (int(n) for n in p["Home"].split(","))
                    here[p["Name"]] = beds.get((MIDDLE + x, y, MIDDLE + z), 0)
            for h in beds.values():
                free[h] += 1
            for h in filter(None, here.values()):
                free[h] = free.get(h, 0) - 1
            return here, free
        wait(lambda: (h := houses()[0]) and all(h.values()), 60, "the village to know its houses", 2)
        here, free = houses()
        print(f"Who sleeps where: {here}. Free beds: {free}", flush=True)
        women = {"Thea", "Frida", "Pia", "Sigrun", "Tala", "Bera", "Greta", "Astrid", "Hilda"}
        folk = {p["Name"]: p for p in near(s, at)}
        pairs = [(a, b) for a in folk for b in folk if a in women and b not in women]
        she, he = next(((a, b) for a, b in pairs if here[a] != here[b]), pairs[0])
        s.host(f"wed {folk[she]['Id']} {folk[he]['Id']}")
        print(f"{she} (house {here[she]}) and {he} (house {here[he]}) are a couple now.", flush=True)
        moved, began, last = dict.fromkeys(here, 0), time.monotonic(), here

        def look():
            nonlocal last
            now, free = houses()
            for name, h in now.items():
                if h and last.get(name) != h:
                    if last.get(name):
                        moved[name] = moved.get(name, 0) + 1
                    print(f"  {time.monotonic() - began:4.0f} s  {name}: house {last.get(name)} -> {h}. Free beds: {free}", flush=True)
                    last = {**last, name: h}
            s.healthy()
            return now, free

        def together():
            now, free = look()
            if not all(now.values()) or now[she] != now[he]:
                return False
            others = [n for n, h in now.items() if h == now[she] and n not in (she, he)]
            return not others or not any(f > 0 for h, f in free.items() if h != now[she])
        wait(together, 420, "the couple to have a house", 3)
        now, free = houses()
        print(f"PASS after {time.monotonic() - began:.0f} s {she} and {he} live in house {now[she]}, and nobody else is there who could sleep elsewhere: {now}. Free beds: {free}", flush=True)
        stop = time.monotonic() + 90  # Longer than it takes them to think of it again.
        while time.monotonic() < stop:
            look()
            time.sleep(3)
        assert max(moved.values()) <= 1, moved
        print(f"PASS nobody moved back and forth: {moved}", flush=True)
        there = set(last)

        def new():
            look()
            return [n for n in last if n not in there and last[n]]
        assert any(f > 0 for f in houses()[1].values()), "No bed is free for somebody new, so this shows nothing."
        s.do("time calendarspeedmul 2", "2")  # Somebody new takes half a day or longer.
        who = wait(new, 1500, "somebody new", 5)[0]
        assert last[who] != last[she], (who, last)
        print(f"PASS {who} came and lives in house {last[who]}, not with {she} and {he}: {last}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

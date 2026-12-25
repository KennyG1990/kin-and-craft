"""Live trial: a wolf between the chests of a camp that has no house yet, ten times (#359).

    python -B tests/live/wolf.py <folder with SocietySim.Cli.dll> [rounds] [seed]
    python -B tests/live/wolf.py <folder with SocietySim.Cli.dll> unguarded [rounds] [seed]
    python -B tests/live/wolf.py <folder with SocietySim.Cli.dll> pack [rounds] [seed]
    python -B tests/live/wolf.py <folder with SocietySim.Cli.dll> asleep [seed]

The people run, and after a while they drive it away together. The trial measures how long nobody can work. A pack is two wolves, and
no guard lives there. One that sleeps sixteen blocks from the chest keeps nobody from working (#374).
"""
import json
import math
from pathlib import Path
import re
import sys
import time

import newcomers
from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/wolf", 47874
WOLF = "game:wolf-eurasian-adult-male"
AFRAID = re.compile("Running from|Looking out|Nowhere to run|Shouting|Hiding|Fighting|Going for")


def asleep(s, at, here, c):
    """A wolf that sleeps lies 15 blocks and more from everybody, again and again, until somebody walks up to it. Up to then nobody has a
    reason to be afraid."""
    ground = s.host(f"lay {c[0]},{c[2]} 26 1")
    spots = [(c[0] - 26 + i, h + 1, c[2] - 26 + j) for j, row in enumerate(ground) for i, h in enumerate(row) if h is not None and abs(h + 1 - c[1]) < 6]
    idle, near_it, rounds, began = 0, 0, 0, time.monotonic()
    while near_it < 60 and time.monotonic() - began < 900:
        s.host(f"calm {MIDDLE + at[0]},{MIDDLE + at[2]} 100")
        s.host("heal")
        wait(lambda: not any(AFRAID.search(p["Now"]["activity"] or "") for p in near(s, at)), 60, "everybody to be calm", 1)
        people = near(s, at)
        assert len(people) == len(here), "Somebody is gone."
        away = lambda q: [math.hypot(q[0] - p["X"], q[2] - p["Z"]) for p in people]  # noqa: E731
        spot = max((q for q in spots if min(away(q)) > 15), key=lambda q: sum(o < 18 for o in away(q)), default=None)
        if not spot:
            time.sleep(2)
            continue
        foe, last, closest, rounds = s.host("spawn %s %d,%d,%d asleep" % (WOLF, *spot)), time.monotonic(), 99, rounds + 1
        while True:
            s.host(f"calm {MIDDLE + at[0]},{MIDDLE + at[2]} 100 {foe}")
            if not s.host(f"asleep {foe}"):
                break  # It woke up by itself. That is another matter.
            people, now = near(s, at), time.monotonic()
            assert len(people) == len(here), "Somebody is gone."
            off = [math.hypot(spot[0] + .5 - p["X"], spot[2] + .5 - p["Z"]) for p in people]
            closest, before = min(closest, *off), closest
            if min(before, *off) < 14.5:
                break  # They can have been closer than 12 since the last look.
            afraid = [p["Name"] for p in people if AFRAID.search(p["Now"]["activity"] or "")]
            near_it, idle, last = near_it + sum(o < 19 for o in off) * (now - last), idle + len(afraid) * (now - last), now
            if afraid:
                print(f"  round {rounds}: {afraid} afraid, {[round(o, 1) for o in off]} blocks away", flush=True)
            if idle > 5 or near_it > 60 or now - began > 900:
                break
            time.sleep(.3)
        s.host(f"gone {foe}")
        assert idle < 3, f"In round {rounds} they were afraid of something that sleeps, for {idle:.0f} s, and nobody was closer to it than {closest:.1f} blocks."
    assert near_it > 60, f"Nobody was there: {near_it:.0f} s in {rounds} rounds"
    print(f"PASS a wolf slept there {rounds} times. People were between 14 and 19 blocks away for {near_it:.0f} s, and afraid for {idle:.0f} s", flush=True)
    s.healthy()


# Whoever runs from a wolf can get far out of the camp (#398), and still belongs to it.
def main(engine, rounds=10, guards=True, many=1, sleeps=False):
    home = HOME if guards else HOME.with_name("wolf-asleep" if sleeps else "wolf-unguarded" if many == 1 else "wolf-pack")
    s = Wild(engine, home, PORT if guards else PORT + (30 if sleeps else 100 * many))
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    results = []
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 11", "time set")
        if not guards:
            s.host("only potter")
        s.do("time calendarspeedmul 0.1", "0.1")
        at, _ = wait(lambda: camps(s), 300, "a place", 3)[0]
        visit(s, at)
        here = settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        chest = s.host(f"find {x - 16},{y - 6},{z - 16} {x + 16},{y + 6},{z + 16} chest-south")[0]
        c = [int(n) for n in chest.split(",")]
        print("The camp of", {p["Name"]: p["Now"]["trade"] for p in here}, "at", at, "and a chest at", c, flush=True)
        if sleeps:
            return asleep(s, at, here, c)
        for n in range(rounds):
            s.host(f"calm {x},{z} 100")
            wait(lambda: not any(AFRAID.search(p["Now"]["activity"] or "") for p in near(s, at, 150)), 60, "everybody to be calm", 1)
            s.host("heal")  # A wound takes a day or two to heal, and these rounds come within minutes.
            pack = [s.host(f"spawn {WOLF} {c[0]},{c[1]},{c[2] + 1}") for _ in range(many)]
            began, free, said, shouted, idle, last, health = time.monotonic(), None, set(), None, 0, time.monotonic(), {}
            lay, since = [], began  # Where they were, and since when they have not moved.
            while time.monotonic() - began < 300:
                s.host(f"calm {x},{z} 100 {' '.join(map(str, pack))}")  # Only these. What comes out of a rift has a trial of its own.
                people, now = near(s, at, 150), time.monotonic()
                if len(people) < len(here):
                    dead = {p["Name"] for p in here} - {p["Name"] for p in people}
                    assert False, (f"{dead} died in round {n + 1}", health)
                scared = [p for p in people if AFRAID.search(p["Now"]["activity"] or "")]
                idle, last = idle + len(scared) * (now - last), now
                health = {p["Name"]: round((s.host("there " + p["Id"]) or {}).get("Health") or 0, 1) for p in people}
                for p in scared:
                    if (line := f"{p['Name']}: {p['Now']['activity']}") not in said:
                        said.add(line)
                        print(f"    {now - began:4.0f} s  {line}", flush=True)
                        shouted = shouted or ("Shouting" in line and now - began) or None
                foes = [f for w in pack if (f := s.host(f"there {w}")) and f.get("Alive", True)]
                # From whoever is closest to it. It may lie down anywhere, as long as nobody is there.
                off = min((math.hypot(f["X"] - p["X"], f["Z"] - p["Z"]) for f in foes for p in people), default=None)
                if len(lay) != len(foes) or any(math.hypot(f["X"] - x0, f["Z"] - z0) > .5 for f, (x0, z0) in zip(foes, lay)):
                    lay, since = [(f["X"], f["Z"]) for f in foes], now
                # People go on with their work 12 blocks from one that sleeps (#374).
                # Now and then it walks off before anybody has seen it.
                if (said or now - began > 60) and not scared and (off is None or off > (12 if now - since > 10 else 20)):
                    free = free or now
                    if now - free > 10:
                        break
                else:
                    free = None
                time.sleep(.5)
            took = (free or time.monotonic()) - began
            results.append(dict(took=round(took), shouted=shouted and round(shouted), lost=round(idle), off=off and round(off), health=health))
            print(f"  Round {n + 1}: after {took:.0f} s nobody is afraid any more. The wolf is {'gone' if off is None else f'{off:.0f} blocks away'}. {results[-1]}", flush=True)
            for w in pack:
                s.host(f"gone {w}")
        s.healthy()
        assert sum(r["lost"] > 0 for r in results) >= rounds * .7, ("Hardly anybody saw it, so this shows nothing.", results)
        # Whoever finds the way home closed waits for a minute and a half. With two wolves that can happen twice.
        slow = [r for r in results if r["took"] > (120 if many == 1 else 180)]
        assert not slow, results
        print(f"PASS {rounds} times {'a wolf' if many == 1 else f'{many} wolves'} came between their chests. They were at work again after {min(r['took'] for r in results)} to {max(r['took'] for r in results)} s, and nobody died", flush=True)
        (home / "report.json").write_text(json.dumps(results), "utf-8")
    finally:
        s.stop()


if __name__ == "__main__":
    words = sys.argv[2:]
    alone = words[:1] in (["unguarded"], ["pack"], ["asleep"]) and words.pop(0)
    if len(words) > (alone != "asleep"):
        newcomers.SEED = words[-1]
    main(Path(sys.argv[1]).resolve(), int(words[0]) if words and alone != "asleep" else 10, not alone, 2 if alone == "pack" else 1, alone == "asleep")

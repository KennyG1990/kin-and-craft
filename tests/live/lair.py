"""Live trial: a wolf lives beside the trees that are closest to a camp (#505).

    python -B tests/live/lair.py <folder with SocietySim.Cli.dll> <saved world> [guard|hurt|pack|bear|two] [rounds]

The saved world is that of ahead.py. The trial takes the timber away, so the wood cutter wants more. Whenever they are far outside at
the trees a wolf comes, and up to the third time it is nowhere else. From then on it stays where it is. The guard goes out to it and
kills it. With "two" there are two wolves side by side and two guards, who go for them together. With "hurt" the guard is not well, with "pack" there
are too many of them, and with "bear" it is a bear, which is too strong for one guard. Then the wood cutter takes other trees.
The camp has timber again within an hour, without the time in which they have to stay inside.
"""
from pathlib import Path
import math
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT, WOLF = ROOT / "run/lair", {"guard": 47990, "hurt": 47994, "pack": 47996, "bear": 47998, "two": 48000}, "game:wolf-eurasian-adult-male"
OUT, OFF, FAR = 42, 13, 110  # From so far outside on it comes, so close to them, and there it waits.


def main(engine, saved, how="guard", rounds=1):
    s = Wild(engine, HOME.with_name("lair-" + how), PORT[how])
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    results = []
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        s.host("rain 0")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        people = lambda: found if len(found := near(s, at, 150)) == 5 else None  # noqa: E731
        here = {p["Id"]: p["Name"] for p in wait(people, 60, "all five of them", 1)}
        if how == "two":  # The builder keeps watch as well.
            arne = next(p["Id"] for p in near(s, at, 150) if p["Now"]["trade"] == "Builder")
            s.host(f"trade {arne} Guard")
            s.host(f"pack {arne} spear-generic-copper:1")
        guards = [p["Id"] for p in near(s, at, 150) if p["Now"]["trade"] == "Guard"]
        assert len(guards) == 1 + (how == "two"), guards
        began, told, pack, deeds, apart = time.time(), {}, [], {}, []

        def look():
            """The wood cutter and the guard, and whoever else lives here."""
            s.host(f"calm {x},{z} 200 {' '.join(pack)}")  # Only these.
            people = near(s, at, 200)
            assert len(people) == len(here), ("Somebody is gone.", set(here.values()) - {p["Name"] for p in people})
            two = {p["Now"]["trade"]: p for p in people}
            for trade in ("Arborist", "Guard"):
                p = two[trade]
                if told.get(trade) != (now := p["Now"]["activity"]):
                    told[trade] = now
                    print(f"  {time.time() - began:5.0f} s  {p['Name']}, {math.hypot(p['X'] - x, p['Z'] - z):.0f} blocks out: {now}", flush=True)
            # Of two guards the one who goes for it, or is closer to it.
            watch = [p for p in people if p["Id"] in guards]
            busy = [p for p in watch if re.match("Going for|Fighting|Waiting for the other", p["Now"]["activity"] or "")]
            for p in busy:
                deeds.setdefault(p["Now"]["activity"].split(" a ")[0], set()).add(p["Name"])
                if len(watch) > 1 and p["Now"]["activity"].startswith("Fighting"):
                    apart.append(round(max(math.hypot(p["X"] - q["X"], p["Z"] - q["Z"]) for q in watch)))
            return two["Arborist"], (busy or watch)[0]

        def timber():
            return any(k.startswith("log-placed-") for k in look()[0]["Pack"] or {})

        def bare():
            for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-"):
                s.host(f"take {c} log-placed-")
        bare()
        wait(lambda: look()[0]["Now"]["activity"] == "Felling marked timber", 420, "a tree to be felled", .3)

        def dry(middle, far, first):
            """A place on land so far from there, as close to that direction as there is one."""
            for off in (far, far - 12, far - 24) if far > 40 else (far, far + 4):
                for turn in range(12):
                    way = first + (turn + 1) // 2 * (.5 if turn % 2 else -.5)
                    a, b = round(middle[0] + off * math.sin(way)), round(middle[1] + off * math.cos(way))
                    high = s.host(f"lay {a},{b} 1 1")[1][1]
                    if high is not None and abs(high - y) < 25:
                        return f"{a},{high + 1},{b}"
            raise AssertionError("There is only water around.")

        def outward(who):
            return math.atan2(who["X"] - x, who["Z"] - z)
        waits = dry((x, z), FAR, outward(look()[0]))
        print("Until then it waits at", waits, flush=True)
        for n in range(rounds):
            if n:
                s.do("time set 8", "time set")
            s.host("heal")
            wait(lambda: not look()[0]["Pack"], 240, "the wood cutter to bring the timber home", 1)
            bare()
            strong = lambda: sum(f["Health"] for w in pack if (f := s.host("there " + w)) and f.get("Alive"))  # noqa: E731
            while not pack or how in ("pack", "two") and strong() <= 26:
                pack.append(s.host(f"spawn {'game:bear-brown-adult-male' if how == 'bear' else WOLF} {waits}"))
            print(f"Round {n + 1}: {len(pack)} of them with {strong():.0f} health", flush=True)
            drives, afraid, third, felled, dead, hunts, ran, beside, inside, before = 0, False, None, None, None, 0, 0, None, 0, None
            end = time.monotonic() + 1200
            while time.monotonic() < end:
                cutter, guard = look()
                foes = [f for w in pack if (f := s.host("there " + w)) and f.get("Alive")]
                if how == "hurt" and (s.host("there " + guard["Id"])["Health"]) > 6:
                    s.host(f"hurt {guard['Id']} 3")
                runs = cutter["Now"]["activity"].startswith("Running from")
                if runs and not afraid and s.host("hour") - ran > .25:  # As the village counts them.
                    drives, ran = drives + 1, s.host("hour")
                    if drives == 3:
                        third = ran
                        if how in ("pack", "two") and len(foes) > 1:
                            deeds.clear(); apart.clear()  # Until now each of them came alone, and one guard was enough.
                            # They stay together where a guard still goes. On their own they part, and one guard goes for one after the other.
                            place = dry((x, z), 55, outward(cutter) + .5)
                            for w in pack:
                                s.host(f"bring {w} {place}")
                                s.host("still " + w)
                afraid = runs
                if before and third and re.match("Running|Hiding|Shouting|Looking out", cutter["Now"]["activity"] or ""):
                    inside += s.host("hour") - before
                before = s.host("hour")
                off = min((math.hypot(f["X"] - guard["X"], f["Z"] - guard["Z"]) for f in foes), default=None)
                # One wolf of a pack that is far from the others is no pack.
                close = len(foes) < 2 or math.hypot(foes[0]["X"] - foes[1]["X"], foes[0]["Z"] - foes[1]["Z"]) < 30
                hunts = max(hunts, off or 0) if guard["Now"]["activity"].startswith("Going for") and (how != "pack" or close and len(foes) > 1) else hunts
                if not foes and not dead:
                    dead = s.host("hour")
                    assert third, f"It was dead after {drives} times, so this shows nothing."
                if not third:
                    s.host("heal " + " ".join(pack))  # What it gets from the guard before that does not count.
                    out = math.hypot(cutter["X"] - x, cutter["Z"] - z)
                    busy = cutter["Now"]["activity"] in ("Walking to the tree", "Felling marked timber")
                    for w, f in zip(pack, foes):
                        if out > OUT and busy and not runs and math.hypot(f["X"] - cutter["X"], f["Z"] - cutter["Z"]) > 30:
                            s.host(f"bring {w} {dry((cutter['X'], cutter['Z']), OFF, outward(cutter))}")
                        elif not runs and not busy and math.hypot(f["X"] - x, f["Z"] - z) < FAR - 30:
                            s.host(f"bring {w} {waits}")
                elif cutter["Now"]["activity"] == "Felling marked timber" and foes:
                    beside = round(min(math.hypot(f["X"] - cutter["X"], f["Z"] - cutter["Z"]) for f in foes))
                elif not felled and any(k.startswith("log-placed-") for k in cutter["Pack"] or {}):
                    felled = s.host("hour")
                # Hurt by them it can run to where nobody gets to. That is as good, when it does not come back for two hours.
                quiet = "Fighting" in deeds and s.host("hour") - max(ran, third or 0) > 2
                if felled and (dead or quiet or how not in ("guard", "two")):
                    break
                time.sleep(.5)
            assert third, f"It drove them away {drives} times only, so this shows nothing."
            results.append(dict(drives=drives, quiet=quiet, timber=felled and round(felled - third - inside, 2), inside=round(inside, 2), dead=dead and round(dead - third, 2), hunts=round(hunts), tree=beside))
            print(f"  Round {n + 1}: {results[-1]}, hours after the third time", flush=True)
            for w in pack:
                s.host("gone " + w)
            pack.clear()
        s.healthy()
        # The time does not count in which it stands before their door, or in which the guard fights one of a pack after the other.
        assert all(r["timber"] is not None and r["timber"] <= 1 and r["inside"] <= 2 for r in results), results
        print(f"  What the guards did: {deeds}. How far apart they were when one of them fought: {sorted(set(apart))}", flush=True)
        if how in ("guard", "two"):
            assert all(r["quiet"] or r["dead"] is not None and r["dead"] <= 1 + (how == "two") for r in results), results
        else:  # They still go for what comes close to them, as before.
            assert all(r["hunts"] <= 41 for r in results), results
            assert all(r["tree"] is None or r["tree"] >= 30 for r in results), f"They fell a tree beside it: {results}"
        if how == "bear":
            assert not deeds, f"One guard alone goes for a bear: {deeds}"
        if how == "two":
            assert len(deeds.get("Fighting", ())) == 2 and min(apart) <= 40 and apart[0] <= 40, (deeds, apart)
        print(f"PASS {rounds} times: timber {[r['timber'] for r in results]} hours after the third time, and nobody died", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.data.parent}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *sys.argv[3:4], *map(int, sys.argv[4:5]))

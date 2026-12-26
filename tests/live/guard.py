"""Live trial: a guard keeps watch over a village (#207), and whoever cannot run hits back (#290).

    python -B tests/live/guard.py <folder with SocietySim.Cli.dll>

A cook is at work and a guard walks about the houses. A wolf comes for the cook. The guard kills it, the cook goes back to
the same meal, and the founder reads it once. A bear is too much for one guard. With a second one, somebody is awake at
every hour, and together they take on the bear. In the night a drifter wakes who sleeps. In the end somebody without any
way out hits back.
"""
import json
import math
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/guard", 47854
HUT = (512040, 512008)
WOLF, DRIFTER, BEAR = "game:wolf-eurasian-adult-male", "game:drifter-normal", "game:bear-black-adult-male"
load.TRADES["guard"] = ("villagersample:resident-halvar", "guard", "Keeping watch")
load.TRADES["guard2"] = ("villagersample:resident-sigrun", "guard", "Keeping watch")


def main(engine):
    s, report = Server(engine, HOME, PORT), {}
    s.command = s.do
    try:
        s.start()
        assert "kinds of creatures hunt villagers here" in s.text(), "Nothing hunts villagers."
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 12", "time set")  # By then a night owl who sleeps long is up too.
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("rain 0")
        s.host("peace")  # Only what this trial brings.
        cook = load.hire(s, "cook", (512060, 3, 512021))
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"move {FOUNDER} 512050,30,512040")  # High above, so that nothing goes for the founder.
        s.host(f"mode {FOUNDER} Spectator")

        def who(i):
            return next((p for p in s.host("people") if p["Id"] == i), None)

        def does(i):
            p = who(i)
            return (p["Now"]["activity"] or "") if p else "gone"

        def told(word):
            return [h["Say"] for h in s.host("heard " + FOUNDER) if word in (h.get("Say") or "")]

        def health(i):
            return (s.host("there " + i) or {}).get("Health")
        g = who(guard)
        assert any("spear-generic-copper" in json.dumps(x) for x in [g["Pack"]]), g
        # A round about the houses.
        began, places = time.monotonic(), []
        while time.monotonic() - began < 100:
            p = who(guard)
            places.append((round(p["X"] - 512050, 1), round(p["Z"] - 512019, 1), p["Now"]["activity"]))
            time.sleep(1)
        report["round"] = places
        watch = [x for x in places if x[2] == "Keeping watch"]
        sides = {(x > 0, z > 0) for x, z, _ in watch if math.hypot(x, z) > 7}
        assert len(watch) > 40 and len(sides) >= 2 and sum(math.dist(a[:2], b[:2]) for a, b in zip(places, places[1:])) > 60, places
        print(f"PASS the guard walks a round: {sum(math.dist(a[:2], b[:2]) for a, b in zip(places, places[1:])):.0f} blocks in 100 s, on {len(sides)} sides of the village", flush=True)

        def fight(kind, at, seconds, prey, killers):
            foe = s.host(f"spawn {kind} %d,3,%d" % at)
            began, steps, last = time.monotonic(), [], {}
            while (seen := s.host("there " + foe)) and seen["Alive"] and time.monotonic() - began < seconds:
                for i in [prey, *killers]:
                    p = who(i)
                    line = f"{p['Name']}: {p['Now']['activity']}" if p else f"{i} is dead"
                    if last.get(i) != line:
                        last[i] = line
                        off = math.dist((p["X"], p["Z"]), (seen["X"], seen["Z"])) if p else -1
                        steps.append((round(time.monotonic() - began, 1), line, round(off, 1), health(i), seen["Health"]))
                        print("  %5.1f s  %s, %.1f blocks from it, health %s. Its health %s" % steps[-1], flush=True)
                time.sleep(.4)
            report[kind + str(at)] = steps
            return foe, seen, time.monotonic() - began, steps

        s.do("villagepact keep 1", "The village keeps")
        wait(lambda: does(cook).startswith("Cooking"), 240, "the cook to cook")
        p = who(cook)
        foe, seen, took, steps = fight(WOLF, (p["X"] + 13, p["Z"] + 4), 90, cook, [guard])
        assert not seen or not seen["Alive"], seen
        assert any("Fighting a" in line for _, line, *_ in steps), steps
        assert (health(guard) or 0) > 0 and (health(cook) or 0) > 0, (health(guard), health(cook))
        said = wait(lambda: told(" killed "), 10, "the news")
        assert len(said) == 1 and " killed a wolf at " in said[0], said
        print(f"PASS the guard killed a wolf within {took:.0f} s and has {health(guard):.0f} of 20 left, the cook {health(cook):.0f}:", said, flush=True)
        wait(lambda: who(cook)["Now"]["result"] == "deposit completed", 300, "the meal")
        print("PASS the cook finished the same meal", flush=True)
        wait(lambda: does(guard) == "Keeping watch", 60, "the guard to go on")

        # A bear is too much for one of them.
        p = who(guard)
        bear = s.host(f"spawn {BEAR} %d,3,%d" % (p["X"] + 9, p["Z"]))
        wait(lambda: does(guard).startswith(("Running from", "Hiding from", "Looking out")), 15, "the guard to run from a bear", .3)
        assert "Fighting" not in does(guard)
        s.host("gone " + bear)
        print("PASS one guard runs from a bear", flush=True)
        second = load.hire(s, "guard2", (512064, 3, 512021))
        s.host(f"move {FOUNDER} 512050,30,512040")
        wait(lambda: health(guard) >= 13, 900, "the guard to get better", 5)
        # One of them sleeps by day. In the evening both are awake, or in the morning when one goes to bed early and the other one late.
        def both():
            return all(does(i).startswith("Keeping watch") for i in (guard, second))  # The first one may be worn out from the night after the wolf.
        for hour in (17, 19, 21, 7, 9, 11):
            s.do(f"time set {hour}", "time set")
            end = time.monotonic() + 60
            while not both() and time.monotonic() < end:
                time.sleep(1)
            if both():
                break
        assert both(), (does(guard), does(second))
        p = who(second)
        foe, seen, took, steps = fight(BEAR, (p["X"] + 9, p["Z"]), 120, second, [guard])
        report["bear"] = [bool(seen and seen["Alive"]), took, health(guard), health(second)]
        assert sum("Fighting a" in line for _, line, *_ in steps) >= 2 and not (seen and seen["Alive"]), report["bear"]
        print(f"PASS two of them killed a bear within {took:.0f} s and have {health(guard)} and {health(second)} left", flush=True)

        # Somebody is awake at every hour.
        shifts = {}
        for hour in (23, 12):
            s.do(f"time set {hour}", "time set")
            def share():
                doing = {i: does(i) for i in (guard, second) if who(i)}
                asleep = [i for i, d in doing.items() if d == "Sleeping"]
                return asleep if len(asleep) == 1 and all(d == "Sleeping" or "watch" in d or "Greeting" in d for d in doing.values()) else None
            shifts[hour] = wait(share, 240, f"one of them to sleep and one to keep watch at {hour}", 1)[0]
        assert shifts[23] != shifts[12], shifts
        print("PASS one sleeps at night and the other one by day", flush=True)
        # Everybody has hours of their own. An early riser who sleeps little is up at two again, and a night owl goes to bed at one.
        in_bed = lambda: does(cook) == "Sleeping" and any(does(i) == "Sleeping" for i in (guard, second))
        for hour in (23, 0, 1, 2, 3, 4):
            s.do(f"time set {hour}", "time set")
            until = time.monotonic() + 90
            while not in_bed() and time.monotonic() < until:
                time.sleep(1)
            if in_bed():
                break
        assert in_bed(), {i: does(i) for i in (cook, guard, second)}
        print(f"The cook and a guard are in bed at {hour}", flush=True)
        sleeper = next(i for i in (guard, second) if does(i) == "Sleeping")
        s.host("gone " + ({guard, second} - {sleeper}).pop())
        time.sleep(2)
        s.host("heal")  # Whoever is still hurt from the bear begins no new fight (#362).
        p = who(cook)
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (p["X"] - 6, p["Z"] - 6))
        assert s.host(f"hurt {cook} 2 {foe}")
        wait(lambda: does(sleeper) != "Sleeping", 15, "the guard to wake up", .3)
        wait(lambda: not (f := s.host("there " + foe)) or not f["Alive"], 90, "the drifter to be dead")
        wait(lambda: any("drifter" in line for line in told(" killed ")), 10, "the news")
        assert (health(cook) or 0) > 0, health(cook)
        print("PASS at night a drifter hurt the cook in bed. The guard woke up and killed it", flush=True)
        s.host("gone " + sleeper)

        # Between four walls with it, and nobody to help.
        s.do("time set 12", "time set")
        s.host("set game:rock-granite 512078,3,512038 512082,6,512042")
        s.host("set game:air 512079,3,512039 512081,6,512041")
        s.host(f"bring {cook} 512079,3,512039")
        foe = s.host(f"spawn {DRIFTER} 512081,3,512041")
        wait(lambda: does(cook).startswith("Fighting back"), 60, "the cook to hit back", .2)
        hurt = wait(lambda: (f := s.host("there " + foe)) and f["Health"] < 12 and f, 30, "the drifter to feel it", .3)
        print(f"PASS whoever cannot get away hits back. The drifter has {hurt['Health']:.1f} of 12 left", flush=True)
        s.host("gone " + foe)
        s.healthy()
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

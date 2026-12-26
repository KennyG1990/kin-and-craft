"""Live trial: a guard goes without sleep because of their duty (#501).

    python -B tests/live/vigil.py <folder with SocietySim.Cli.dll> [two|week|skip|tired]

A cook and one guard live in a village. A drifter hurts the cook in the evening. The guard stays up in that night while the
cook sleeps, is worn out before the morning and says so, also after the server was started again. They sleep by day. The next
night is quiet, and they go to bed like everybody else. With a second guard nobody goes to bed before the other one is up. That is all
that happens with "two". With "week" two guards who should sleep at the same time get through seven days, and with "skip" the players sleep
through six nights, so that each of them takes seconds. With "tired" drifters come by day, and one who is worn out goes for them later.
"""
import math
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/vigil", {"": 47988, "two": 48020, "week": 48002, "skip": 48004, "tired": 48008}
HUT = (512040, 512008)
load.TRADES["guard"] = ("villagersample:resident-halvar", "guard", "Keeping watch")
load.TRADES["guard2"] = ("villagersample:resident-sigrun", "guard", "Keeping watch")


def main(engine, how=""):
    two = how != ""
    s = Server(engine, HOME.with_name("vigil" + ("-" + how) * bool(how)), PORT[how])
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 7", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("rain 0")
        s.host("peace")  # Only what this trial brings.
        cook = load.hire(s, "cook", (512060, 3, 512021))
        guard = load.hire(s, "guard", (512062, 3, 512021))
        for who in (cook, guard):
            s.host(f"nature {who} hardworking")  # Both go to bed at ten. For an early riser an attack at six counts for the next night, too.

        def away():
            s.host(f"move {FOUNDER} 512050,30,512040")  # High above, so that nothing goes for the founder.
            s.host(f"mode {FOUNDER} Spectator")
        away()

        def now(i, what="activity"):
            p = next((p for p in s.host("people") if p["Id"] == i), None)
            assert p, f"{i} is gone"
            return p["Now"][what] or ""

        def told(word):
            return [h["Say"] for h in s.host("heard " + FOUNDER) if word in (h.get("Say") or "")]

        def watches(seconds, *who):
            """What each of them does in that time."""
            seen, end = {i: set() for i in who}, time.monotonic() + seconds
            while time.monotonic() < end:
                for i in who:
                    seen[i].add(now(i))
                time.sleep(1)
            return seen
        if not two:
            time.sleep(30)  # Every 20 seconds the village looks at who is up. From then on their hours count.
            s.do("time set 18", "time set")  # From eight on it would count for the next night as well.
            p = next(p for p in s.host("people") if p["Id"] == cook)
            foe = s.host("spawn game:drifter-normal %d,3,%d" % (p["X"] - 6, p["Z"] - 6))
            assert s.host(f"hurt {cook} 2 {foe}")
            wait(lambda: not (f := s.host("there " + foe)) or not f["Alive"], 120, "the drifter to be dead")
            news = wait(lambda: told("stays up tonight and keeps watch"), 60, "the news that the guard stays up")
            assert len(news) == 1, news
            print("PASS in the evening a drifter hurt the cook, and the guard killed it:", news, flush=True)

            s.do("time set 23", "time set")
            wait(lambda: now(cook) == "Sleeping", 240, "the cook to sleep", 1)
            seen = watches(45, guard)[guard]
            assert "Sleeping" not in seen and any(a.startswith("Keeping watch") for a in seen), seen
            assert now(guard, "duty") == "alone", now(guard, "duty")
            print(f"PASS at night the cook sleeps and the guard is up: {sorted(seen)}", flush=True)

            s.do("time set 4", "time set")
            wait(lambda: now(guard, "duty") == "worn", 60, "the guard to be worn out", 1)
            wait(lambda: now(guard) == "Keeping watch, worn out", 90, "the guard to go on all the same", 1)
            print("PASS at four they are worn out, and still keep watch", flush=True)
            s.stop()
            s.start()
            s.join(FOUNDER, (512050, 30, 512040), "admin")
            away()
            back = wait(lambda: [p["Id"] for p in s.host("people") if "guard" in str(p["Now"]["trade"]).lower()], 60, "the guard")
            guard = back[0]
            cook = next(p["Id"] for p in s.host("people") if p["Id"] != guard)
            s.host("peace")
            wait(lambda: now(guard, "duty") == "worn", 60, "the guard to be worn out after a restart", 1)
            seen = watches(30, guard)[guard]
            assert "Sleeping" not in seen, seen
            print(f"PASS after a restart of the server as well: {sorted(seen)}", flush=True)

            s.do("time set 10", "time set")
            wait(lambda: now(guard) == "Sleeping", 240, "the guard to sleep by day", 1)
            assert now(cook) != "Sleeping"
            print("PASS in the morning the guard goes to bed, and the cook is up", flush=True)

            s.do("time set 19", "time set")
            wait(lambda: now(guard) != "Sleeping", 120, "the guard to get up", 1)
            assert now(guard, "duty") == "" or wait(lambda: now(guard, "duty") == "", 60, "nothing to be left of it", 1), now(guard, "duty")
            s.do("time set 23", "time set")
            wait(lambda: now(guard) == "Sleeping" and now(cook) == "Sleeping", 300, "both of them to sleep", 1)
            assert len(told("stays up tonight and keeps watch")) == 0, "Again without a reason."
            print("PASS after a quiet night they go to bed at night like everybody else", flush=True)

        if how == "tired":
            s.do("time set 10", "time set")
            far = {0: [], 25: []}
            for hours in (0, 25) * 3:
                s.host("heal")
                wait(lambda: now(guard).startswith("Keeping watch"), 60, "the guard to be on their round", .3)
                s.host(f"awake {guard} {hours}")
                foe, off = None, 27
                while True:
                    own, other = (next(p for p in s.host("people") if p["Id"] == i) for i in (guard, cook))
                    if foe and (own["Now"]["activity"] or "").startswith(("Going for", "Fighting")):
                        break
                    assert off > 6, "The guard does not see it at all."
                    # It comes closer step by step, on the side where the cook is not.
                    dx, dz = own["X"] - other["X"], own["Z"] - other["Z"]
                    way = math.hypot(dx, dz) or 1
                    x, z = own["X"] + off * dx / way, own["Z"] + off * dz / way
                    s.host("move %s %d,24,%d" % (FOUNDER, x, z))  # The game takes a drifter away when no player is within 32 blocks.
                    if foe is None:
                        foe = s.host("spawn game:drifter-normal %d,3,%d" % (x, z))
                    else:
                        s.host("bring %s %d,3,%d" % (foe, x, z))
                    time.sleep(.6)
                    off -= .5
                far[hours].append(off)
                wait(lambda: not (f := s.host("there " + foe)) or not f["Alive"], 120, "the drifter to be dead")
            print(f"  How far away it was when the guard set out, rested: {far[0]}, worn out: {far[25]}", flush=True)
            # They look twice a second, and walk on in the meantime.
            assert min(far[0]) >= max(far[25]) + 3, far
            print("PASS a guard who is worn out notices a drifter later than a rested one", flush=True)
            s.healthy()
            return s.stop()

        # Two of them.
        s.do("time set 12", "time set")
        s.host(f"mode {FOUNDER} Survival")
        second = load.hire(s, "guard2", (512064, 3, 512021))
        away()
        if not two:
            for i in (guard, second):
                s.host(f"awake {i} 16")  # Whoever slept last night, or was hired today, is rested, and would only go to bed tomorrow.
            wait(lambda: (now(guard) == "Sleeping") != (now(second) == "Sleeping"), 300, "one of them to sleep by day", 1)
        if how == "skip":
            tired = lambda: {i: round(s.host(f"awake {i}"), 1) for i in (guard, second)}  # noqa: E731
            for night in range(6):
                s.do("time set 21", "time set")
                time.sleep(22)  # The village has looked once since then.
                s.do("time calendarspeedmul 64", "64")  # As fast as when everybody on the server sleeps.
                began = s.host("hour")
                wait(lambda: s.host("hour") - began >= 9.5, 30, "the night to be over", .1)
                s.do("time calendarspeedmul 0.5", "0.5")
                time.sleep(22)
                print(f"  After night {night + 1} they have been awake for {tired()} hours", flush=True)
            assert max(tired().values()) < 20, f"Nights that the players sleep through wear them out: {tired()}"
            seen = watches(30, guard, second)
            assert not any("worn" in a for acts in seen.values() for a in acts), seen
            print("PASS after six nights that the players slept through no guard is worn out", flush=True)
            s.healthy()
            return s.stop()
        if how == "week":
            for i in (guard, second):
                s.host(f"bedtime {i} 22")
            s.do("time calendarspeedmul 3", "3")  # A day in eight minutes. Faster, and the way to bed takes hours of their sleep.
            began, slept, day, end = s.host("hour"), {}, 0, time.monotonic() + 4200
            while (passed := s.host("hour") - began) < 7 * 24 and time.monotonic() < end:
                doing = {i: now(i) for i in (guard, second)}
                hours = {i: round(s.host(f"awake {i}"), 1) for i in (guard, second)}
                assert list(doing.values()).count("Sleeping") < 2, f"Both sleep after {passed:.0f} hours: {doing}, awake for {hours} hours"
                for i, a in doing.items():
                    if a == "Sleeping":
                        slept[(i, int(passed // 24))] = slept.get((i, int(passed // 24)), 0) + 1
                if passed // 24 > day:
                    day = int(passed // 24)
                    print(f"  After {day} days they have been awake for {hours} hours", flush=True)
                time.sleep(.5)
            assert passed >= 7 * 24, passed
            nobody = [(i, d) for i in (guard, second) for d in range(1, 7) if not slept.get((i, d))]
            assert not nobody, f"Without sleep on that day: {nobody}"
            print(f"PASS for seven days one of them was always awake, and both slept every day: {slept}", flush=True)
            s.healthy()
            return s.stop()
        both, hours = [], []
        for hour in (23, 10, 23, 10, 23, 10):
            s.do(f"time set {hour}", "time set")
            asleep = set()
            end = time.monotonic() + 75
            while time.monotonic() < end:
                doing = {i: now(i) for i in (guard, second)}
                sleeps = {i for i, a in doing.items() if a == "Sleeping"}
                asleep |= sleeps
                if len(sleeps) == 2:
                    both.append((hour, round(end - time.monotonic())))
                time.sleep(1)
            hours.append((hour, len(asleep)))
        assert not both, f"Both slept: {both}"
        print(f"PASS with two of them somebody is always awake: {hours}", flush=True)

        # Whoever manages the village wants both of them to sleep at the same time. One goes, and the other one waits.
        for i in (guard, second):
            s.host(f"bedtime {i} 22")
        s.do("time set 12", "time set")
        for i, hours in ((guard, 6), (second, 4)):
            s.host(f"awake {i} {hours}")  # So many days in a few minutes have left nobody the time to sleep.
        # From here on the clock really runs: a day in six minutes. With a jump from night to noon their sleep would not count.
        s.do("time calendarspeedmul 4", "4")
        slept, waits, began, end = {guard: 0, second: 0}, 0, s.host("hour"), time.monotonic() + 900
        last = began
        while (hour := s.host("hour")) - began < 43 and time.monotonic() < end:
            doing = {i: now(i) for i in (guard, second)}
            assert list(doing.values()).count("Sleeping") < 2, f"Both sleep: {doing}, awake for {[s.host(f'awake {i}') for i in (guard, second)]} hours"
            waits += any(now(i, "duty") == "relief" for i in (guard, second))
            for i, a in doing.items():
                slept[i] += (a == "Sleeping") * (hour - last)
            last = hour
            time.sleep(.5)
        print("  Hours of sleep in 43 hours:", {i: round(h, 1) for i, h in slept.items()}, "and somebody waited", waits, "times", flush=True)
        assert waits, "Nobody waited for the other one, so this shows nothing."
        # Who has the night and who has the day is up to them: whoever has been awake longer goes first.
        assert min(slept.values()) >= 5, "One of them got next to no sleep."
        print("PASS with the same bedtime one sleeps and the other one waits, and both get their sleep", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:3])

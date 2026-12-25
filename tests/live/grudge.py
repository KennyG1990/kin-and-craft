"""Live trial: the guards of a village go for a player who hurts its people (#370).

    python -B tests/live/grudge.py <folder with SocietySim.Cli.dll>

A stranger hurts the cook once, and the guard goes for them at once, and lets them go when they are far away. The founder of the village
may have an accident: nothing happens after two blows, and after the third the guard goes for the founder too. Nobody goes for a player in
creative mode. A tame wolf of the village counts like its people: it does not bite the founder for one blow, guard and wolf go for a
stranger who hits it, and they let go of them when they have died, whatever it was.
"""
import math
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT, STRANGER = ROOT / "run/grudge", 47898, "Stranger"
load.TRADES["guard"] = ("villagersample:resident-halvar", "guard", "Keeping watch")


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 12", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        cook = load.hire(s, "cook", (512060, 3, 512021))
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"nature {guard} friendly")  # #465. With the founder beside them they only greeted, and never went on their round.
        s.do("villagepact keep 0", "The village keeps")
        s.join(STRANGER, (512050, 3, 512036))
        for name in (FOUNDER, STRANGER):
            s.host(f"mode {name} Survival")
        body = {name: s.host("body " + name) for name in (FOUNDER, STRANGER)}

        def does(i):
            p = next((p for p in s.host("people") if p["Id"] == i), None)
            return (p["Now"]["activity"] or "") if p else "gone"

        def health(i):
            return s.host("there " + i)["Health"]

        def goes(name):
            return does(guard).startswith(("Going for " + name, "Fighting " + name))

        def told(name, word):
            return [h["Say"] for h in s.host("heard " + name) if word in (h.get("Say") or "")]
        wait(lambda: does(guard) == "Keeping watch", 120, "the guard to keep watch", 1)

        # The guard hears it at the other end of the village too (#433).
        far = lambda: math.dist(*[(p["X"], p["Z"]) for p in (s.host("there " + i) for i in (guard, str(body[STRANGER])))])  # noqa: E731
        s.host(f"move {STRANGER} 512020,3,512036")
        wait(lambda: far() > 30, 120, "the guard to be far away", .3)
        print(f"The guard is {far():.0f} blocks away", flush=True)
        s.host(f"hurt {cook} 1 {body[STRANGER]}")
        began = time.monotonic()
        wait(lambda: goes(STRANGER), 10, "the guard to go for the stranger", .3)
        took = time.monotonic() - began
        before = health(body[STRANGER])
        wait(lambda: health(body[STRANGER]) < before, 60, "the guard to strike", .3)
        print(f"PASS the guard goes for a stranger {took:.1f} s after the first blow, and strikes: {health(body[STRANGER]):.1f} of {before:.1f}", flush=True)
        assert told(STRANGER, "go for you") and told(FOUNDER, "go for " + STRANGER), (told(STRANGER, ""), told(FOUNDER, "")[-3:])
        s.host(f"move {STRANGER} 512170,3,512036")
        wait(lambda: does(guard) == "Keeping watch", 30, "the guard to let them go", .5)
        print("PASS the guard lets them go when they are far away", flush=True)

        # The same for a blow at a wolf of the village.
        s.host("heal")
        p = next(p for p in s.host("people") if p["Id"] == guard)
        beside = "{},{},{}".format(int(p["X"]) + 4, int(p["Y"]), int(p["Z"]))
        wolf = s.host(f"spawn villagersample:tamewolf-adult-male {beside}")
        off = lambda name: math.dist(*[[s.host("there " + i)[k] for k in "XZ"] for i in (wolf, body[name])])  # noqa: E731
        time.sleep(12)  # The village looks after its wolves every few seconds.
        s.host(f"move {FOUNDER} {beside}")
        whole = health(body[FOUNDER])
        s.host(f"hurt {wolf} 1 {body[FOUNDER]}")
        end = time.monotonic() + 15
        while time.monotonic() < end:
            assert not goes(FOUNDER), does(guard)
            time.sleep(.5)
        assert health(body[FOUNDER]) >= whole, "The wolf bit the founder."
        print("PASS the wolf does not bite the founder for one blow:", told(FOUNDER, "You hurt"), flush=True)
        s.host(f"move {FOUNDER} 512050,3,512030")
        s.host(f"hurt {body[STRANGER]} 100")  # With that they paid for the first blow.
        wait(lambda: not s.host(f"there {body[STRANGER]}")["Alive"], 10, "the stranger to die", .3)
        s.host(f"revive {STRANGER}")
        s.do("time add 48 hour", "Added")  # The first blow is forgotten by then.
        s.do("time set 12", "time set")
        at = s.host("there " + wolf)  # It goes with the guard, who walks about.
        s.host(f"move {STRANGER} {int(at['X']) + 4},{int(at['Y'])},{int(at['Z'])}")
        s.host(f"hurt {wolf} 1 {body[STRANGER]}")
        wait(lambda: goes(STRANGER), 10, "the guard to go for whoever hits a wolf", .3)
        assert told(STRANGER, "a wolf of ours"), told(STRANGER, "")[-3:]
        wait(lambda: off(STRANGER) < 3, 20, "the wolf to go for them as well", .3)
        print("PASS guard and wolf go for a stranger who hits the wolf:", told(STRANGER, "a wolf of ours")[-1], flush=True)
        s.host(f"hurt {body[STRANGER]} 100")  # Something else kills them.
        wait(lambda: does(guard) == "Keeping watch", 30, "the guard to let go of the dead", .5)
        s.host(f"revive {STRANGER}")
        whole, end = health(body[STRANGER]), time.monotonic() + 20
        while time.monotonic() < end:
            assert not goes(STRANGER) and health(body[STRANGER]) >= whole, (does(guard), health(body[STRANGER]), whole)
            time.sleep(.5)
        print("PASS a stranger who died and came back is left alone", flush=True)
        s.host("gone " + wolf)
        s.host("leave " + STRANGER)

        s.host("heal")
        p = next(p for p in s.host("people") if p["Id"] == guard)
        s.host(f"move {FOUNDER} {int(p['X']) + 4},{int(p['Y'])},{int(p['Z'])}")
        for n in (1, 2):
            s.host(f"hurt {cook} 4 {body[FOUNDER]}")
            end = time.monotonic() + 12
            while time.monotonic() < end:
                assert not goes(FOUNDER), (n, does(guard))
                time.sleep(.4)
        assert told(FOUNDER, "That hurt!"), told(FOUNDER, "")[-3:]
        print("PASS the founder can have an accident:", told(FOUNDER, "That hurt!"), flush=True)
        s.host("heal")
        s.host(f"hurt {cook} 4 {body[FOUNDER]}")
        wait(lambda: goes(FOUNDER), 10, "the guard to go for the founder", .3)
        before = health(body[FOUNDER])
        wait(lambda: health(body[FOUNDER]) < before, 30, "the guard to strike", .3)
        print(f"PASS after the third blow the guard goes for the founder too: {health(body[FOUNDER]):.1f} of {before:.1f}", flush=True)
        s.host(f"mode {FOUNDER} Creative")
        wait(lambda: does(guard) == "Keeping watch", 20, "the guard to stop", .5)
        print("PASS nobody goes for a player in creative mode", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

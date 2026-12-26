"""Live trial: a guard cannot get to a wolf, leaves it alone, and fights it as soon as it comes down (#516).

    python -B tests/live/outofreach.py <folder with SocietySim.Cli.dll>

A wolf stands on a rock beside the village. No way leads up there. The guard tries, gives up after a while and walks the round
again. They try again later, but they keep watch most of the time. Then the wolf stands on the ground in front of the village,
and they go for it at once, although they had given it up.
"""
import math
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/outofreach", 48012
ROCK, TOP, GROUND = (512042, 512020), 8, "512044,3,512028"  # Seven blocks beside their round.
load.TRADES["guard"] = ("villagersample:resident-halvar", "guard", "Keeping watch")


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 10", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"move {FOUNDER} 512050,30,512040")
        s.host(f"mode {FOUNDER} Spectator")
        x, z = ROCK
        s.host(f"set game:rock-granite {x - 3},3,{z - 3} {x + 3},{TOP - 1},{z + 3}")

        def now():
            return next(p for p in s.host("people") if p["Id"] == guard)
        wait(lambda: now()["Now"]["activity"] == "Keeping watch", 60, "the guard to walk the round", 1)
        wolf = s.host(f"spawn game:wolf-eurasian-adult-male {x},{TOP},{z}")
        s.host("still " + wolf)
        began, looks, last = time.monotonic(), [], ""
        while time.monotonic() - began < 300:
            p, w = now(), s.host("there " + wolf)
            assert w["Alive"] and w["Y"] > TOP - .5, w
            doing = p["Now"]["activity"] or ""
            looks.append((time.monotonic() - began, doing.startswith("Going for"), p["X"], p["Z"]))
            if doing != last:
                print(f"  {looks[-1][0]:4.0f} s  {math.hypot(p['X'] - w['X'], p['Z'] - w['Z']):3.0f} blocks from it: {doing}", flush=True)
                last = doing
            time.sleep(1)
        tries = sum(b[1] and not a[1] for a, b in zip([(0, False)] + looks, looks))
        share = sum(l[1] for l in looks) / len(looks)
        walked = sum(math.dist(a[2:], b[2:]) for a, b in zip(looks, looks[1:]))
        print(f"  They went for it {tries} times, which took {share:.0%} of the time, and walked {walked:.0f} blocks.", flush=True)
        assert tries, "They never went for it, so this shows nothing."
        assert share < .4 and walked > 150, (share, walked)
        print("PASS they leave it alone after a while and keep watch", flush=True)
        # Just when they do not care about it.
        wait(lambda: now()["Now"]["activity"] == "Keeping watch", 60, "the guard to walk the round", .5)
        s.host(f"bring {wolf} {GROUND}")
        down = time.monotonic()
        wait(lambda: not (s.host("there " + wolf) or {}).get("Alive"), 120, "the wolf on the ground to be killed", .5)
        print(f"PASS on the ground it is dead after {time.monotonic() - down:.0f} s", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

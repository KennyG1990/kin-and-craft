"""Live trial: a player joins beside villagers, again and again, and hears about all of them (#517).

    python -B tests/live/joining.py <folder with SocietySim.Cli.dll> [<times>]

The game tells players about others from a thread of its own, and the mod adds its channels to people at the same time. Somebody
joins and leaves many times where eight villagers stand. The log must have no error. Then a thread reads as the game does it while
the mod adds thousands of times. In the way from before that breaks, and now it must not.
"""
from pathlib import Path
import sys
import time

from server import FOUNDER, GUEST, ROOT, Server

HOME, PORT = ROOT / "run/joining", 48014
WHO = ["ivo", "frida", "pia", "bram", "tala", "linus", "halvar", "sigrun"]


def main(engine, times="25"):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.host("peace")
        people = [s.host(f"spawn villagersample:resident-{who} {512046 + n},3,512014") for n, who in enumerate(WHO)]
        for n in range(int(times)):
            s.join(GUEST, (512050, 3, 512012))
            time.sleep(1.5)
            s.host(f"leave {GUEST}")
            # They are new to the game as well: it reads them for everybody, and the mod adds to them.
            s.host(f"gone {people.pop(0)}")
            people.append(s.host(f"spawn villagersample:resident-{WHO[n % len(WHO)]} {512046 + n % 8},3,512015"))
        assert "Collection was modified" not in s.text(), "The game gave up telling a player about others."
        print(f"PASS {times} times somebody joined and heard about all of them", flush=True)
        broke = s.host(f"reads {people[-1]} 20000", 60)
        assert broke["Before"] > 0, f"Nothing broke in the old way, so this shows nothing: {broke}"
        assert broke["Now"] == 0, broke
        print(f"PASS while a thread reads: broken {broke['Before']} times in the way from before, and never now", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:3])

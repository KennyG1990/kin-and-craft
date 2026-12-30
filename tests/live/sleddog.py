"""Live trial: a guard leaves a wolf alone that a player has raised by hand, unless it goes after somebody (#914).

    python -B tests/live/sleddog.py <folder with SocietySim.Cli.dll>

SledWerks notes on such a wolf that it trusts people. It is not needed here, because the wolf comes with that note. It sleeps close to
the guard, who walks past. Then a wild one sleeps in the same way, and the guard goes for it. In the end one with the note goes after
the villagers, and the guard fights it like any other.
"""
import math
from pathlib import Path
import re
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/sleddog", 48284
WOLF, MIDDLE = "game:wolf-eurasian-adult-male", (512050, 512019)
AGAINST = re.compile("Running from|Looking out|Nowhere to run|Shouting|Hiding|Fighting|Going for")
load.TRADES["guard"] = ("kinandcraft:resident-halvar", "guard", "Keeping watch")


def main(engine):
    s = Server(engine, HOME, PORT)
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 12", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")  # Only what this trial brings.
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"move {FOUNDER} 512050,30,512040")  # High above, so that nothing goes for the founder.
        s.host(f"mode {FOUNDER} Spectator")

        def now():
            p, = [p for p in s.host("people") if p["Id"] == guard]
            return p, p["Now"]["activity"] or ""
        wait(lambda: now()[1] == "Keeping watch", 120, "the guard to keep watch", 1)

        def beside(notes, seconds=30):
            """One that sleeps lies 8 blocks from the guard, again and again, until the guard was close to it for so long. What the guard does against it, or None."""
            close, began = 0, time.monotonic()
            while close < seconds and time.monotonic() - began < 240:
                p, _ = now()
                x, z = p["X"] - MIDDLE[0], p["Z"] - MIDDLE[1]
                off = math.hypot(x, z) or 1
                foe = s.host(f"spawn {WOLF} {int(p['X'] + 8 * x / off)},3,{int(p['Z'] + 8 * z / off)} asleep {notes}")
                last = time.monotonic()
                while close < seconds and s.host(f"asleep {foe}"):
                    p, does = now()
                    wolf, at = s.host(f"there {foe}"), time.monotonic()
                    close, last = close + (at - last) * (math.dist((p["X"], p["Z"]), (wolf["X"], wolf["Z"])) < 12), at
                    if AGAINST.search(does):
                        s.host(f"gone {foe}")
                        return does
                    time.sleep(.3)
                s.host(f"gone {foe}")
                wait(lambda: not AGAINST.search(now()[1]), 60, "the guard to be calm", .5)  # It woke up. That is another matter.
            assert close >= seconds, f"The guard was close to it for only {close:.0f} s, so this shows nothing."
            return None
        does = beside("raised")
        assert does is None, f"The guard has something against a wolf that a player has raised: {does}"
        print("PASS a wolf that a player has raised sleeps beside the guard for half a minute, and nobody minds", flush=True)
        does = beside("")
        assert does, "The guard leaves a wild wolf alone as well, so this shows nothing."
        print(f"PASS a wild one that sleeps there is a danger: {does}", flush=True)

        p, _ = now()
        foe = s.host(f"spawn {WOLF} {int(p['X']) + 5},3,{int(p['Z'])} awake raised")
        does = wait(lambda: AGAINST.search(now()[1]) and now()[1], 90, "the raised wolf to go after the guard, and the guard to fight", .3)
        print(f"PASS one with the note that goes after them is fought: {does}", flush=True)
        s.host(f"gone {foe}")
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

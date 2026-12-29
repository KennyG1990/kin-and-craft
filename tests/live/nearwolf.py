"""Live trial (#448): a wolf stands behind the trees beside a camp. It is too far from everybody for them to run, and too close to the
trees for anybody to go there. The wood cutter does something else until it is gone, and does not walk to the tree far outside of the camp.

    python -B tests/live/nearwolf.py <folder with SocietySim.Cli.exe>

Afterwards the near trees fall, and then the far one, so it was within reach all the time.
"""
from pathlib import Path
import sys
import time

from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/nearwolf", 48254
NEAR = ["512064,3,512011", "512070,3,512011"]
FAR = (512064, 512076)
WOLF, LAIR = "game:wolf-eurasian-adult-male", "512066,3,511984"


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512025), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host(f"move {FOUNDER} 512050,30,512030")
        s.host("rain 0")
        s.do("time set 22", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("testsite arborstore", "Site ready.")
        # The chest by the trees is theirs before the day begins. Otherwise the cook takes it, and nobody could fell anything.
        wait(lambda: "(arborist)" in (told := s.do("testsite campworkplaces")) and "512068,3,512017" in told, 120, "a chest for the wood cutter", 2)
        wolf = s.host(f"spawn {WOLF} {LAIR}")
        x, z = FAR
        s.host(f"set game:soil-medium-none {x - 1},2,{z - 1} {x + 1},2,{z + 1}")
        s.host(f"set game:leaves-grown1-pine {x - 1},5,{z - 1} {x + 1},7,{z + 1}")
        s.host(f"set game:log-grown-pine-ud {x},3,{z} {x},6,{z}")

        def cutter():
            return next((p for p in s.host("people") if (p["Now"].get("trade") or "") == "Arborist"), None)

        def stands(at):
            return any("log-grown" in k for k in s.host(f"tally {at} {at}"))

        far = f"{x},3,{z}"
        assert all(stands(at) for at in [*NEAR, far])
        wait(cutter, 120, "a wood cutter", 1)
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        last, waits, south, until = None, 0, 0, time.monotonic() + 240
        while time.monotonic() < until:
            p = cutter()
            step = [p["Now"].get(k) for k in ("activity", "result", "lacking")]
            if step != last:
                print("  ", step, f"z {p['Z']:.0f}", flush=True)
                last = step
            waits += "not safe by the trees" in (step[2] or "")
            s.host(f"bring {wolf} {LAIR}")  # Otherwise it walks about.
            assert not any(word in (step[2] or "") for word in ("outside the village", "at 64, 3, 76")), step  # They already think of the far one.
            south = max(south, p["Z"])
            assert all(stands(at) for at in [*NEAR, far]), "A tree fell while the wolf lay there."
            time.sleep(1)
        assert south < z - 20, f"They walked out of the camp, to {south:.0f}."
        assert waits > 5, f"They said only {waits} times that it is not safe by the trees."
        print(f"PASS the wood cutter stays in the camp (at most at {south:.0f}) and says why, {waits} times", flush=True)

        s.host("gone " + wolf)
        wait(lambda: not any(stands(at) for at in NEAR), 420, "the near trees to fall", 2)
        assert stands(far), "The far tree fell first."
        print("PASS without the wolf the near trees fall, and the far one stands", flush=True)
        wait(lambda: not stands(far), 600, "the far tree to fall", 2)
        print("PASS then they go to the far one, so it was within reach", flush=True)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

"""Live trial (#271): whoever died just before a crash, or while the mod was switched off, stays dead. Whoever is only lost comes back (#260).

    python -B tests/live/crashdead.py <folder with SocietySim.Cli.exe>

Three people live in a village. The trial site lets the first one die and puts back what the world had saved before, as after a crash. The
second one dies without the mod noticing. The third one vanishes alive. restored.py has the case in which somebody lives again in an older
copy of the world.
"""
import json
from pathlib import Path
import sys
import time

from load import hire
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/crashdead", 48084


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.do("time set 12", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.host("peace")
        s.do("testsite crashdead", "Site ready.")
        for trade, x in (("arborist", 512060), ("cook", 512062), ("potter", 512064)):
            hire(s, trade, (x, 3, 512021))
        s.host(f"move {FOUNDER} 512062,3,512010")
        print("  ", s.do("testsite crashdead_arm", "Armed "), flush=True)

        def state():
            told = s.do("testsite crashdead_status", "cAlive")
            return json.loads(told[told.rindex('{"aAlive"'):].splitlines()[0])

        wait(lambda: state()["cAlive"] == 1, 60, "the one who was only lost to come back", 2)
        time.sleep(12)  # So long they look for somebody before they bring them back.
        now = state()
        assert now["aAlive"] == 0 and now["aFallen"] and not now["aGrant"], now
        print("PASS whoever died before the crash stays dead, and their place is free", flush=True)
        assert now["bAlive"] == 0 and now["bFallen"] and not now["bGrant"], now
        print("PASS so does whoever died while the mod was off", flush=True)
        assert now["cAlive"] == 1 and not now["cFallen"] and now["cGrant"], now
        print("PASS whoever was only lost is back, once, and lives here", flush=True)
        s.healthy("Failure to parse near offset")  # The game reads the braces in the answer of the trial site as places for words.
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

"""Live trial (#815): a commission of the guild ends by itself after a day, and the list that other mods read says so.

    python -B tests/live/bountyends.py <folder with SocietySim.Cli.exe>

A big creature is seen near a village, so the village asks for bolts. A day later nobody has seen another one. Nothing else happens in
the village that would write the list again.
"""
from pathlib import Path
import json
import sys
import time

from load import hire
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/bountyends", 48076


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("peace")
        s.host("rain 0")
        assert s.host("wanted") == {}, s.host("wanted")
        hire(s, "arborist", (512060, 3, 512021))
        seen = json.loads(s.do("testsite batch20_push_sighting", "Batch20 ").split("Batch20 ", 1)[1].splitlines()[0])
        assert seen["commissions"] == 1, seen
        asked = s.host("wanted")
        assert asked.get("fangforge:harpoonbolt-steel", 0) > 0, asked
        print("PASS the village asks for", asked, flush=True)

        s.do("time add 20", "")
        time.sleep(70)  # The list is written again once a minute.
        assert s.host("wanted") == asked, s.host("wanted")
        print("PASS after 20 hours it still does", flush=True)
        s.do("time add 5", "")
        wait(lambda: s.host("wanted") == {}, 75, "the list to be empty", 2)
        print("PASS after a day nobody asks for anything", flush=True)
        s.healthy("Failure to parse near offset 9")  # The game reads the braces in the answer of the trial site as places for words.
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

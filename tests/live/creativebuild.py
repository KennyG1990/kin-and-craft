"""#710. A village builds from an empty chest in Creative. Changing back stops free placement.

    python -B tests/live/creativebuild.py <engine folder>
"""
from pathlib import Path
import sys
import time
from uuid import uuid4

from players import Village
from server import FOUNDER, ROOT, STAND, YARD, spot, wait


def main(engine):
    s = Village(engine, ROOT / "run" / ("creative-" + uuid4().hex[:10]), 48220)
    print("Trial in", s.home)
    try:
        s.start()
        s.join(FOUNDER, STAND, "admin")
        s.do("time set 12", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("testsite home", "Site ready.")
        chest = lambda: s.host("chest " + spot(YARD))
        for code in chest():
            s.host(f"take {spot(YARD)} {code}")
        assert not chest()
        s.person = s.host("spawn kinandcraft:resident-thea 512066,3,512019")
        s.identity = wait(lambda: s.host("identity " + s.person), 15, "the builder's identity")
        s.meet(FOUNDER)
        ticket = s.talk(FOUNDER, "begin")["Ticket"]
        wait(lambda: s.talk(FOUNDER, "review", ticket)["State"] == "review", 30, "the offer", .5)
        s.talk(FOUNDER, "confirm", ticket)
        wait(lambda: "leave" in s.replies(FOUNDER), 30, "the builder to join", 1)
        def mode(name):
            assert s.host(f"mode {FOUNDER} {name}") == name
        def blocks():
            return s.host("cells 511999,3,511965 512117,17,512079")
        initial = blocks()
        mode("Creative")
        s.meet(FOUNDER)
        answer = s.talk(FOUNDER, "ownhouse", "2")
        print("House", answer["State"], answer.get("Said"))
        assert answer["State"] == "done"
        last = None
        def measure():
            nonlocal last
            p = next(p for p in s.host("people") if p["Id"] == s.person)
            state = p["Now"]
            added = {k: v for k, v in blocks().items() if k not in initial}
            now = (state["activity"][:80], (state["lacking"] or "")[:60], len(added))
            if now != last:
                print(now, p["Pack"])
                last = now
            s.healthy()
            assert not chest() and not p["Pack"], (chest(), p["Pack"])
            return added
        wait(lambda: len(measure()) >= 5, 170, "five new blocks without supplies", 2)
        print("PASS a builder placed blocks without supplies")
        mode("Survival")
        time.sleep(4)
        stopped = measure()
        for i in range(8):
            time.sleep(2)
            assert measure() == stopped
        def short():
            assert measure() == stopped
            return "still needs" in last[1]
        wait(short, 90, "the builder to ask for materials in Survival", 2)
        print("PASS construction stopped and the same builder requested materials in Survival")
        mode("Creative")
        wait(lambda: len(measure()) >= len(stopped) + 3, 180, "Creative work to resume", 2)
        print("PASS placement resumed without supplying materials")
        before = measure()
        s.stop()
        s.start()
        s.join(FOUNDER, STAND, "admin")
        mode("Creative")
        wait(lambda: any(p["Name"] == "Thea" for p in s.host("people")), 40, "Thea to return", 1)
        s.person, = [p["Id"] for p in s.host("people") if p["Name"] == "Thea"]
        wait(lambda: len(measure()) >= len(before) + 3, 180, "building to resume after restarting", 2)
        print("PASS building resumed after a restart without supplies")
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

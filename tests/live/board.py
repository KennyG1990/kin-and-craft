"""Live trial: a hiring board, and somebody who comes because of it (#286).

    python -B tests/live/board.py <folder with SocietySim.Cli.dll>

Nobody comes to the village by themselves. The founder puts up a board and looks for a man who is a smith and a night owl.
What a window sends goes through the network as from a real one. Whoever comes is like that, walks to the board and is hired.
"""
from pathlib import Path
import sys
import time

from newcomers import World, arrival, far
from players import Village
from server import FOUNDER, GUEST, ROOT, spot, wait

HOME, PORT, BOARD = ROOT / "run/board", 47830, 52515


class Boards(World, Village):
    at = None

    def put_up(self, *places):
        """On the first of these places where nobody stands."""
        for x, z in places:
            self.at = x, self.host(f"lay {x},{z} 0 1")[0][0] + 1, z
            stands = self.host(f"put {FOUNDER} villagersample:hiringboard-north {spot(self.at)}")
            if stands.startswith("villagersample:hiringboard-") and "multiblock" in stands:
                return
        raise AssertionError(stands)

    def board(self, who, put=None, down=None):
        ask = dict(At=dict(zip("XYZ", self.at)) | dict(Dimension=0), Put=put, Down=down)
        if put or down:
            return self.click(who, "me", BOARD, ask)

        def told():  # The window asks again every two seconds. Somebody who has just joined may not hear the first answer.
            try:
                return self.click(who, "me", BOARD, ask, 2)
            except TimeoutError:
                return None
        return wait(told, 20, "the board to answer")


def notice(trade="", sex="", must=(), never=(), count=1, **more):
    return dict(Id="", Duty=trade, Sex=sex, Must=list(must), Never=list(never), Count=count) | more


def applicant(s, place, seconds, known=()):
    """The days go by quickly until somebody has read it."""
    s.do("time calendarspeedmul 40", "40")
    try:
        said = wait(lambda: s.told("has read the notice of Oak"), seconds, "somebody to read it", .3)
    finally:
        s.do("time calendarspeedmul 1", "1")
    return arrival_of(s, place, said, known)


def arrival_of(s, place, said, known):
    s.told = lambda words, who=FOUNDER, told=said: told
    try:
        name, _, _ = arrival(s, place, known, 5, words="")
    finally:
        del s.told
    return name, s.people()[name]


def main(engine):
    s = Boards(engine, HOME, PORT)
    try:
        s.start()
        _, oak = s.meadow()
        s.join(FOUNDER, oak, "admin")
        s.join(GUEST, (oak[0] + 3, oak[1], oak[2]))
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 9", "time set")
        s.put_up((oak[0] + 9, oak[2]))
        assert s.board(FOUNDER)["Problem"] == "village", "It belongs to no village yet."
        s.do("villagepact found Oak", "Founded Oak.")
        s.do("villagepact newcomer off", "Nobody new comes to Oak.")
        empty = s.board(FOUNDER)
        assert empty["Village"] == "Oak" and empty["Mine"] and not empty["Notes"] and not empty["Problem"], empty
        assert not s.board(GUEST)["Mine"]
        print(f"PASS the board of Oak stands at {s.at} and is empty", flush=True)

        # What makes no sense is refused by the server too, whoever sent it.
        for who, ask, no in ((GUEST, notice("smith"), "owner"), (FOUNDER, notice("soldier"), "unclear"), (FOUNDER, notice("smith", must=["earlyriser", "nightowl"]), "nobody"),
                             (FOUNDER, notice("smith", must=["rich"]), "unclear"), (FOUNDER, notice("smith", count=99), "unclear")):
            answer = s.board(who, ask)
            assert answer["Problem"] == no and not answer["Notes"], (no, answer)
        print("PASS a guest can read it only, and the server refuses what nobody could be", flush=True)

        owl = s.board(FOUNDER, notice("smith", "man", ["nightowl"], ["gruff"], Ready=-5, Applicant="me"))["Notes"]
        assert len(owl) == 1 and 15 < owl[0]["Hours"] <= 48 and not owl[0]["Who"], owl
        two = s.board(FOUNDER, notice("cook", count=2))["Notes"]
        assert len(two) == 2 and 1 < two[1]["Hours"] < 3, two
        assert len(s.board(FOUNDER, down=two[1]["Notice"]["Id"])["Notes"]) == 1 and len(s.board(GUEST, down=owl[0]["Notice"]["Id"])["Notes"]) == 1
        s.do("villagepact newcomer", "The hiring board looks for one more.")
        s.stop()
        s.start()
        s.join(FOUNDER, oak)
        again = s.board(FOUNDER)["Notes"]
        assert len(again) == 1 and again[0]["Notice"] == owl[0]["Notice"], (owl, again)
        print(f"PASS two notices go up, one comes down, and after a restart the other one is there: in {again[0]['Hours']:.0f} hours", flush=True)

        name, who = applicant(s, s.at, 120)
        assert who["Kind"] == "resident-viggo" and "nightowl" in who["Who"] and "gruff" not in who["Who"] and who["Notice"] == "smith,nightowl", who
        assert far(who, s.at) <= 8 and s.board(FOUNDER)["Notes"][0]["Who"] == name, who
        print(f"PASS {name} is a man, a smith and a night owl, and came to the board: {who['Who']}", flush=True)
        s.hire(name, oak, "smith")
        wait(lambda: not s.board(FOUNDER)["Notes"], 20, "the notice to come down", 1)
        print("PASS the notice is gone when they are hired", flush=True)

        # Without the board nobody reads it. With a new one somebody does.
        s.board(FOUNDER, notice("baker", "woman", count=2))
        gone = s.host(f"break {FOUNDER} {spot(s.at)}")
        assert gone == "game:air game:air", gone
        assert s.board(FOUNDER)["Problem"] == "far"
        s.do("time add 14 hours", "")
        time.sleep(5)
        assert len(s.people()) == 1, s.people()
        s.do(f"time set 9", "time set")
        s.put_up((oak[0] + 9, oak[2]), (oak[0] + 9, oak[2] + 3), (oak[0] + 6, oak[2] - 3))
        said = wait(lambda: s.told("has read the notice of Oak"), 30, "somebody to read the new board", .5)
        baker, who = arrival_of(s, s.at, said, [name])
        assert who["Kind"] == "resident-greta", who
        print("PASS nobody comes without the board, and a baker comes when it stands again", flush=True)

        # A second board shows the same, and goes on when the first one is gone. The others come all the same.
        first = s.at
        s.put_up((oak[0] - 8, oak[2]), (oak[0] - 8, oak[2] + 3), (oak[0] - 6, oak[2] - 3))
        second = s.at
        s.host(f"move {FOUNDER} {spot(oak)}", 60)
        assert [n["Who"] for n in s.board(FOUNDER)["Notes"]] == [baker], s.board(FOUNDER)
        s.host(f"break {FOUNDER} {spot(first)}")
        s.do("villagepact newcomer", "The hiring board looks for one more.")
        s.do("villagepact newcomer on", "can come to Oak again")
        s.do("time calendarspeedmul 30", "30")
        other = wait(lambda: next(iter(set(s.people()) - {name, baker}), None), 90, "somebody who read nothing", .5)
        s.do("time calendarspeedmul 1", "1")
        s.do("villagepact newcomer off", "Nobody new comes to Oak.")
        assert baker in s.people(), "They still wait."
        s.do("villagepact newcomer", f"{other} (")
        print("PASS a second board goes on, and a notice keeps nobody else away", flush=True)

        # Somebody else's land: a guest can still read it.
        s.join(GUEST, (oak[0] + 3, oak[1], oak[2]))
        s.host(f"claim {spot((second[0] - 2, second[1] - 2, second[2] - 2))} {spot((second[0] + 2, second[1] + 3, second[2] + 2))}")
        up = (second[0], second[1] + 1, second[2])
        assert [s.host(f"may {GUEST} {spot(p)}") for p in (second, up, (second[0] + 1, second[1] - 1, second[2]))] == [True, True, False]
        print("PASS a guest can read it on claimed land, and use nothing else there", flush=True)

        # An admin does not want to wait.
        s.board(FOUNDER, notice("glass", "woman", ["quick"]))
        s.do("villagepact newcomer call", "is on the way.")
        said = wait(lambda: s.told("has read the notice of Oak"), 10, "them", .3)
        glass, who = arrival_of(s, s.at, said, [name, baker])
        assert who["Kind"] == "resident-astrid" and "quick" in who["Who"], who
        notes = s.board(FOUNDER)["Notes"]
        assert [n["Who"] for n in notes] == [baker, glass], notes
        print("PASS an admin can call the next one", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())

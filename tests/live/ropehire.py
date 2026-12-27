"""Live trial: a player hires somebody with the trade of another mod (#425).

    python -B tests/live/ropehire.py <folder with SocietySim.Cli.dll>

The mod in tests/live/Ropes brings the rope maker. A player founds a village, and the hiring board offers this trade too. They ask for
one, somebody comes and is hired in a talk. In the village stands one chest with twine and a knife. The rope maker takes it for their work
and makes the coils that the file asks for. When a player takes the chest away with all that is in it and puts up another one, they work there.
"""
import shutil
import sys
import time
from pathlib import Path

from board import Boards, applicant, notice
from ropes import MOD
from server import FOUNDER, ROOT, spot, wait
from untyped import Untyped

HOME, PORT = ROOT / "run/ropehire", 48050
FLAX = "coil-flax"


class Hires(Boards, Untyped):
    def take_on(self, trade, middle):
        """Asks for somebody on the hiring board, and hires whoever comes. Their name."""
        began = time.monotonic()
        self.board(FOUNDER, put=notice(trade))
        name, person = applicant(self, middle, 300)
        self.person = person["Id"]
        self.identity = self.host("identity " + self.person)
        self.meet(FOUNDER)
        offer = self.talk(FOUNDER, "work")
        wait(lambda: self.talk(FOUNDER, "review", offer["Ticket"])["State"] == "review", 30, "an answer to the offer", .5)
        self.talk(FOUNDER, "confirm", offer["Ticket"])
        wait(lambda: "leave" in self.replies(FOUNDER), 30, "them to join", 1)
        print(f"PASS {name} was asked for on the board and lives here {time.monotonic() - began:.0f} s later", flush=True)
        return name


def main(engine):
    s = Hires(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0}', "utf-8")
    shutil.copytree(MOD, s.data / "Mods/ropes")
    began, told = time.monotonic(), []
    try:
        s.start()
        _, middle = s.meadow()
        s.join(FOUNDER, middle, "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("peace")
        s.do("time set 9", "time set")
        mine = s.page(FOUNDER, "found", "Oak")
        assert mine["Village"] == "Oak" and mine["Problem"] is None, mine
        s.do("villagepact newcomer off", "Nobody new comes to Oak.")
        s.put_up((middle[0] + 9, middle[2]))
        trades = s.board(FOUNDER)["Trades"]
        assert "ropemaker" in trades and "tarmaker" not in trades, trades
        s.board(FOUNDER, put=notice("ropemaker"))
        print(f"PASS the board offers {len(trades)} trades, the rope maker among them and nobody without work", flush=True)
        name, person = applicant(s, middle, 300)
        assert person["Now"]["trade"] == "Rope maker", person
        print(f"PASS {name}, a rope maker, comes because of the notice", flush=True)

        def chest_at(x, z):
            at = x, s.host(f"lay {x},{z} 0 1")[0][0] + 1, z
            s.host(f"set chest-east {spot(at)} {spot(at)}")
            return spot(at)
        x, z = middle[0] + 2, middle[2] + 2
        bed = x, s.host(f"lay {x},{z} 0 1")[0][0] + 1, z
        assert s.host("bed " + spot(bed)) == "BlockEntityBed"
        chest = chest_at(x + 4, z)
        s.host(f"fill {chest} flaxtwine:12 knife-generic-copper:1")
        whole, = s.host(f"wear {chest} knife")
        s.person = person["Id"]
        s.identity = s.host("identity " + s.person)
        s.meet(FOUNDER)
        offer = s.talk(FOUNDER, "work")
        wait(lambda: s.talk(FOUNDER, "review", offer["Ticket"])["State"] == "review", 30, "an answer to the offer", .5)
        s.talk(FOUNDER, "confirm", offer["Ticket"])
        wait(lambda: "leave" in s.replies(FOUNDER), 30, "them to join", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s {name} lives in Oak", flush=True)

        def coils(at):
            now = s.people()[name]
            if not told or told[-1] != now["Now"]["activity"]:
                told.append(now["Now"]["activity"])
                print(f"  {time.monotonic() - began:5.0f} s  {name}: {told[-1]} {now['Pack'] or ''}", flush=True)
            s.healthy()
            return s.host(f"chest {at}").get(FLAX, 0)
        wait(lambda: coils(chest) >= 3, 600, "three coils in the chest", 2)
        left = s.host(f"chest {chest}")
        assert left.get("flaxtwine", 0) == 0 and s.host(f"wear {chest} knife") == [whole - 6], (left, whole, s.host(f"wear {chest} knife"))
        print(f"PASS after {time.monotonic() - began:.0f} s three coils lie there, for twelve pieces of twine and six cuts of the knife", flush=True)

        # Another chest, somewhere else. The first one is gone.
        s.host(f"set air {chest} {chest}")
        second = chest_at(x + 4, z + 5)
        s.host(f"fill {second} flaxtwine:12 knife-generic-copper:1")
        wait(lambda: coils(second) >= 3, 600, "three coils in the other chest", 2)
        print(f"PASS after {time.monotonic() - began:.0f} s they work at the other chest, because the first one is gone", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Give the folder that holds SocietySim.Cli.dll.")
    main(Path(sys.argv[1]).resolve())

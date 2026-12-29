"""#713. Real production orders in a disposable server with no materials in any workplace chest."""
from pathlib import Path
import re
import sys
from uuid import uuid4

from server import Server, FOUNDER, ROOT, STAND, hire, spot, wait

TRADES = {
    "carpentry": ("nico", "carpentry", "Carpentry", "plank-oak"),
    "weave": ("elsa", "weave", "Weaving", "linen-normal-down"),
    "smith": ("bera", "smith day", "Smithing", "hammer-copper"),
    "cook": ("pia", "cook", "Cooking", "bowl-blue-meal"),
    "baker": ("otto", "baker", "Baking", "bread-spelt-perfect"),
    "potter": ("tala", "potter day", "Pottery", "bowl-blue-fired"),
    # Somebody cooks there and has no pot. It takes four pieces of clay, and a bowl takes one. Whoever comes for a day only works when they are asked.
    "pot": ("tala", "potter stay", "Pottery", "claypot-blue-fired"),
    "glass": ("enno", "glass day", "Glassmaking", "glass-plain"),
}
CHESTS = ["512077,3,512012", "512075,3,512011", "512071,3,512011"]


class Empty(Server):
    def do(self, command, *args):
        reply = super().do(command, *args)
        if command.startswith("testsite "):
            for at in self.chests:
                for code in self.host("chest " + at):
                    self.host(f"take {at} {code}")
                assert not self.host("chest " + at), at
        if command.startswith("villagepact found "):
            super().do("villagepact keep 0", "The village keeps")
        return reply


def cook(s):
    """Somebody else who lives there and cooks, with a bed in the open."""
    bed = 512058, 3, 512016
    put = s.host(f"put {FOUNDER} game:bed-wood-head-north {spot(bed)}")
    assert put.startswith("game:bed-"), put
    # A bed lies where the player looks to, so its head can be on either side.
    bed = tuple(map(int, next(iter(s.host(f"cells {bed[0] - 1},3,{bed[2] - 1} {bed[0] + 1},3,{bed[2] + 1} bed-.*head"))).split(",")))
    person = s.host(f"spawn kinandcraft:resident-pia {bed[0] + 2},3,{bed[2]}")
    s.host(f"move {FOUNDER} {spot((bed[0] + 1, 3, bed[2] - 2))}", 60)
    assert s.host(f"look {FOUNDER} {spot(bed)}") == spot(bed), "Somebody is in the way of the bed."
    s.do("villagepact bed", "Selected bed")
    ticket = re.search(r"[0-9a-f]{32}", s.do(f"villagepact offer {person} cook stay", "Considering"))[0]
    wait(lambda: "Cooking" in s.do("villagepact review " + ticket), 30, "an answer to the offer", 1)
    s.do("villagepact confirm " + ticket, "Joined")
    wait(lambda: "cook" in s.do("villagepact roster", "population"), 30, "the cook to join", 1)
    s.host(f"move {FOUNDER} {spot(STAND)}", 60)


def main(engine, trade):
    name, job, label, product = TRADES[trade]
    s = Empty(engine, ROOT / "run" / (trade + "-" + uuid4().hex[:10]), 48330)
    s.chests = ["512075,3,512013", "512077,3,512021", "512078,3,512017"] if trade == "smith" else CHESTS
    direct = trade in ("carpentry", "weave")
    if direct:
        s.chests = ["512060,3,512026"]
    print("Trial in", s.home)
    try:
        s.start()
        s.join(FOUNDER, STAND, "admin")
        s.host("rain 0")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.host(f"mode {FOUNDER} Survival")
        pot, trade = trade == "pot", "potter" if trade == "pot" else trade
        person = hire(s, "kinandcraft:resident-" + name, job, label, "home" if direct else "smithy" if trade == "smith" else trade)
        word = {"smith": "hammer", "carpentry": "boards", "weave": "linen"}.get(trade, trade)
        if direct:
            assert s.host(f"look {FOUNDER} {s.chests[0]}") == s.chests[0]
            s.do("villagepact supply", "Selected supply")
        order = f"villagepact {word} {person}"
        refusal = s.do(order)
        assert ("Need " in refusal if direct else "chest" in refusal.lower()), refusal
        assert s.host(f"mode {FOUNDER} Creative") == "Creative"
        if pot:  # A potter who is asked makes a bowl. The pot is what they think of themselves.
            cook(s)
            s.do("villagepact keep potter 2", "potter 2")
            s.do("time calendarspeedmul 1", "1")  # Now and then they look for something to do.
        else:
            s.do(order, "requested" if direct else "ordered")
        if trade == "smith":
            s.do("time calendarspeedmul 1")
        last, fast = None, False

        def done():
            nonlocal last, fast
            worker = next(p for p in s.host("people") if p["Id"] == person)
            state = worker["Now"]
            step = state["activity"], state.get("result"), worker["Pack"]
            if step != last:
                print(step)
                last = step
            burning = "h left" in step[0] or step[0] == "Sleeping"
            if trade in ("potter", "glass") and burning != fast:
                fast = burning
                s.do(f"time calendarspeedmul {8 if fast else 1 if pot else 0.1}")
            assert state.get("job") != "blocked", state
            return any(s.host("chest " + at).get(product, 0) > 0 for at in s.chests)
        wait(done, 900 if trade == "smith" else 420, "a finished " + product, 2)
        stored = [s.host("chest " + at) for at in s.chests]
        if trade == "glass":
            assert any(box.get("burnedbrick-fire", 0) for box in stored), stored
        print("PASS", trade, stored)
        s.healthy()
    finally:
        s.stop()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

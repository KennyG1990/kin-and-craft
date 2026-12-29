"""#713. Real production orders in a disposable server with no materials in any workplace chest."""
from pathlib import Path
import sys
from uuid import uuid4

from server import Server, FOUNDER, ROOT, STAND, hire, wait

TRADES = {
    "carpentry": ("nico", "carpentry", "Carpentry", "plank-oak"),
    "weave": ("elsa", "weave", "Weaving", "linen-normal-down"),
    "smith": ("bera", "smith day", "Smithing", "hammer-copper"),
    "cook": ("pia", "cook", "Cooking", "bowl-blue-meal"),
    "baker": ("otto", "baker", "Baking", "bread-spelt-perfect"),
    "potter": ("tala", "potter day", "Pottery", "bowl-blue-fired"),
    # Somebody cooks there and has no pot. It takes four pieces of clay, and a bowl takes one.
    "pot": ("tala", "potter day", "Pottery", "claypot-blue-fired"),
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
        if trade == "pot":
            trade = "potter"
            hire(s, "kinandcraft:resident-pia", "cook", "Cooking", "cook")
        person = hire(s, "kinandcraft:resident-" + name, job, label, "home" if direct else "smithy" if trade == "smith" else trade)
        word = {"smith": "hammer", "carpentry": "boards", "weave": "linen"}.get(trade, trade)
        if direct:
            assert s.host(f"look {FOUNDER} {s.chests[0]}") == s.chests[0]
            s.do("villagepact supply", "Selected supply")
        order = f"villagepact {word} {person}"
        refusal = s.do(order)
        assert ("Need " in refusal if direct else "chest" in refusal.lower()), refusal
        assert s.host(f"mode {FOUNDER} Creative") == "Creative"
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
                s.do(f"time calendarspeedmul {8 if fast else 0.1}")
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

"""#592: a gate of bars that goes straight up, notch by notch.

    python -B tests/live/drawgate.py <engine folder>

A yard with walls around it has a gate, three wide and three high, and a winch beside it. A player turns it by hand, lets go halfway, and it stays there. They bring it all the way up and down again,
bar it, and then it does not move. Somebody stands under it, and it waits. An axle pulls it up by itself. The server ends halfway up and it goes on from the same notch. A drifter does not get in as
long as the gate is down. One click brings down a gate that hangs halfway. A second winch gets no hold of it, a new one does when the first is gone, and none that stands
outside of a claim moves the gate in it. In the end ten of them move at once, and the trial measures what that costs the server.
"""
import sys
import time
from pathlib import Path

from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/drawgate", 48106
X, Y, Z = 512040, 3, 512040  # The lowest corner of the gate. The ground of this world is one below.


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (X + 1, Y, Z - 4), "admin")
        s.do("time set 10", "time set")
        s.host("rain 0")
        s.host("peace")
        winch = f"{X + 4},{Y},{Z + 1}"
        gate = lambda: {tuple(map(int, p.split(","))): code.split("-")[1] for p, code in s.host(f"cells {X - 1},{Y - 1},{Z} {X + 3},{Y + 7},{Z} gatebars").items()}
        know = lambda: s.host(f"winch {winch}")
        full = lambda **more: {k: know()[k] for k in more} == more

        def walls():
            """A yard of ten blocks, and a high wall in front with an opening in it."""
            for a in (f"{X - 5},{Y},{Z} {X - 1},{Y + 6},{Z}", f"{X + 3},{Y},{Z} {X + 8},{Y + 6},{Z}", f"{X},{Y + 7},{Z} {X + 2},{Y + 7},{Z}",
                      f"{X - 5},{Y},{Z + 1} {X - 5},{Y + 4},{Z + 10}", f"{X + 8},{Y},{Z + 1} {X + 8},{Y + 4},{Z + 10}", f"{X - 5},{Y},{Z + 10} {X + 8},{Y + 4},{Z + 10}"):
                s.host(f"set planks-oak-ud {a}")
        walls()
        s.host(f"set kinandcraft:gatebars-full0-we {X},{Y},{Z} {X + 2},{Y + 2},{Z}")
        s.host(f"set kinandcraft:gatewinch-0-east {winch} {winch}")
        assert not know()["Known"]

        # By hand.
        s.host(f"press {FOUNDER} {winch} 3")
        time.sleep(3.6)
        half = know()
        assert half["Known"] and 2 <= half["Raised"] <= 8, half
        shown = gate()
        assert {c[1] for c in shown} == set(range(Y + half["Raised"] // 4, Y + 3 + -(-half["Raised"] // 4))), (half, shown)
        time.sleep(2)
        assert know()["Raised"] == half["Raised"], (half, know())
        print(f"PASS turned by hand for three seconds it hangs at notch {half['Raised']} of 12 and stays there: {sorted(set(shown.values()))}", flush=True)
        s.host(f"press {FOUNDER} {winch} 12")
        wait(lambda: full(Up=True), 15, "the gate to be up", .3)
        assert {c[1] for c in gate()} == {Y + 3, Y + 4, Y + 5} and not any(s.host(f"cells {X},{Y},{Z} {X + 2},{Y + 2},{Z}").values()), gate()
        print("PASS all the way up the whole opening is free", flush=True)
        time.sleep(1)

        # Somebody stands under it.
        sheep = s.host(f"spawn game:sheep-bighorn-adult-female {X + 1},{Y},{Z}")
        s.host(f"still {sheep}")
        healthy = s.host(f"there {sheep}")["Health"]
        s.host(f"press {FOUNDER} {winch} .2")
        time.sleep(5)
        waits = know()
        assert waits["Wants"] == "down" and 3 <= waits["Raised"] <= 9 and s.host(f"there {sheep}")["Health"] == healthy, (waits, healthy)
        print(f"PASS it waits above somebody who stands there, at notch {waits['Raised']}", flush=True)
        s.host(f"gone {sheep}")
        wait(lambda: full(Down=True), 10, "the gate to go down", .3)
        assert gate() == {(x, y, Z): "foot0" if y == Y else "full0" for x in range(X, X + 3) for y in range(Y, Y + 3)}, gate()
        print("PASS when they have gone it goes all the way down", flush=True)

        # Barred.
        s.host(f"press {FOUNDER} {winch} .2 shift")
        assert full(Barred=True) and set(v for c, v in gate().items() if c[1] == Y) == {"barred"}, (know(), gate())
        s.host(f"press {FOUNDER} {winch} 2")
        time.sleep(2.5)
        assert full(Barred=True, Raised=0), know()
        s.host(f"press {FOUNDER} {winch} .2 shift")
        assert full(Barred=False), know()
        print("PASS a barred gate does not move, and without the bar it can again", flush=True)

        # An axle. The rotor of the game that needs no wind.
        s.host(f"set creativerotor-east {X + 5},{Y},{Z + 1} {X + 5},{Y},{Z + 1}")
        wait(lambda: know()["Speed"] > .05, 30, "the axle to turn the winch", .5)
        s.host(f"press {FOUNDER} {winch} .1")
        wait(lambda: know()["Raised"] >= 5, 60, "the axle to pull the gate up", .1)
        at, now = know(), time.monotonic()
        s.healthy()
        s.stop()
        s.start()
        s.join(FOUNDER, (X + 1, Y, Z - 4), "admin")
        after = wait(know, 60, "the winch", .2)
        print(f"  Before the server ended: {at}. After that: {after}", flush=True)
        assert at["Raised"] <= after["Raised"], (at, after)
        wait(lambda: full(Up=True), 60, "it to go on by itself", .3)
        print("PASS an axle pulls it up, and after a restart halfway it goes on from the same notch to the top", flush=True)

        # Who comes from outside.
        s.host(f"press {FOUNDER} {winch} .1")
        wait(lambda: full(Down=True), 15, "the gate to be down", .3)
        s.do("worldconfig creatureHostility aggressive", "")
        s.host(f"mode {FOUNDER} Survival")
        s.host(f"move {FOUNDER} {X + 1},{Y},{Z + 7}", 30)
        drifter = s.host(f"spawn game:drifter-normal {X + 1},{Y},{Z - 6}")
        end, near = time.time() + 40, 99
        while time.time() < end:
            t = s.host(f"there {drifter}")
            assert not t or t["Z"] < Z + .5 or not X - 5 < t["X"] < X + 9, t  # It may walk around the yard outside.
            near = min(near, abs(Z - t["Z"])) if t and X <= t["X"] < X + 3 else near
            time.sleep(.3)
        print(f"PASS a drifter does not get in while it is down. The closest it came was {near:.1f} blocks", flush=True)
        s.host(f"gone {drifter}")
        s.host("peace")

        # Whoever only clicks while it hangs halfway lets it down.
        s.host(f"mode {FOUNDER} Creative")
        s.host(f"move {FOUNDER} {X + 1},{Y},{Z - 4}", 30)
        s.host(f"set air {X + 5},{Y},{Z + 1} {X + 5},{Y},{Z + 1}")
        time.sleep(2)
        s.host(f"press {FOUNDER} {winch} 3")
        time.sleep(3.6)
        half = know()
        assert half["Wants"] == "up" and 2 <= half["Raised"] <= 8, half
        s.host(f"press {FOUNDER} {winch} .1")
        wait(lambda: full(Down=True), 10, "the gate to come down after a click", .2)
        print(f"PASS one click brings it down from notch {half['Raised']}, without an axle", flush=True)

        # A second winch for the same gate.
        second = f"{X - 2},{Y},{Z + 1}"
        s.host(f"set kinandcraft:gatewinch-0-west {second} {second}")
        s.host(f"press {FOUNDER} {second} 2")
        time.sleep(2.5)
        assert not s.host(f"winch {second}")["Known"] and full(Raised=0), (s.host(f"winch {second}"), know())
        s.host(f"set air {second} {second}")
        print("PASS a second winch cannot take a gate that hangs on another one", flush=True)

        # The winch goes while the gate hangs halfway, and a new one comes.
        bars = lambda: s.host(f"cells {X - 1},{Y - 1},{Z} {X + 3},{Y + 9},{Z} gatebars")  # noqa: E731
        s.host(f"press {FOUNDER} {winch} 3")
        time.sleep(3.6)
        assert 2 <= know()["Raised"] <= 8, know()
        s.host(f"set air {winch} {winch}")
        assert len(bars()) == 9 and {c[1] for c in gate()} == {Y, Y + 1, Y + 2}, gate()
        s.host(f"set kinandcraft:gatewinch-0-east {winch} {winch}")
        s.host(f"press {FOUNDER} {winch} 12")
        wait(lambda: full(Up=True), 15, "the gate to be up on its new winch", .3)
        assert len(bars()) == 9, bars()
        # Up there it stays when something stands below. The next winch knows that it hangs high.
        block = f"{X + 1},{Y + 2},{Z}"
        s.host(f"set planks-oak-ud {block} {block}")
        s.host(f"set air {winch} {winch}")
        assert {c[1] for c in gate()} == {Y + 3, Y + 4, Y + 5}, gate()
        s.host(f"set air {block} {block}")
        s.host(f"set kinandcraft:gatewinch-0-east {winch} {winch}")
        s.host(f"press {FOUNDER} {winch} .1")
        wait(lambda: full(Down=True), 15, "the gate to come down on its third winch", .3)
        assert len(bars()) == 9 and {c[1] for c in gate()} == {Y, Y + 1, Y + 2}, gate()
        print("PASS without its winch the gate comes down, a new one knows how high it hangs, and there are always nine bars", flush=True)

        # Somebody else's gate. The claim ends before the winch of the stranger.
        s.host(f"press {FOUNDER} {winch} .2 shift")
        assert full(Barred=True), know()
        s.host(f"set air {winch} {winch}")
        s.host(f"claim {X - 1},{Y - 1},{Z} {X + 3},{Y + 9},{Z + 1}")  # The last place does not belong to it.
        s.host(f"mode {FOUNDER} Survival")
        s.host(f"set kinandcraft:gatewinch-0-east {winch} {winch}")
        s.join("Stranger", (X + 1, Y, Z - 4))
        s.host("mode Stranger Survival")
        for how in ("2", ".2 shift", "2"):
            s.host(f"press Stranger {winch} {how}")
            time.sleep(2.2)
        assert set(v for c, v in gate().items() if c[1] == Y) == {"barred"} and {c[1] for c in gate()} == {Y, Y + 1, Y + 2}, (know(), gate())
        print("PASS a winch outside of a claim does not move the gate in it, and does not take its bar away", flush=True)
        s.host("claim")
        s.host("leave Stranger")
        s.host(f"press {FOUNDER} {winch} .2 shift")
        assert full(Barred=False), know()

        # Ten at once.
        for n in range(9):
            z = Z + 14 + 4 * n
            s.host(f"set kinandcraft:gatebars-full0-we {X},{Y},{z} {X + 2},{Y + 2},{z}")
            s.host(f"set kinandcraft:gatewinch-0-east {X + 4},{Y},{z} {X + 4},{Y},{z}")
            s.host(f"set creativerotor-east {X + 5},{Y},{z} {X + 5},{Y},{z}")
        reels = [winch] + [f"{X + 4},{Y},{Z + 14 + 4 * n}" for n in range(9)]

        def pace(what, seconds):
            s.host("pace start")
            until = time.time() + seconds
            while time.time() < until:
                for r in reels:  # The questions cost something too, so they are asked both times.
                    if s.host(f"winch {r}")["Wants"] == "" or not what:
                        s.host(f"press {FOUNDER} {r} .1" if what else f"winch {r}")
                time.sleep(.5)
            steps = {int(ms): n for ms, n in s.host("pace end")["Steps"].items()}
            return sum(ms * n for ms, n in steps.items()) / max(1, sum(steps.values()))
        still, moving = pace(False, 25), pace(True, 25)
        print(f"PASS ten gates that go up and down all the time cost {moving - still:.2f} ms for each step of the server ({still:.2f} without, {moving:.2f} with)", flush=True)
        assert moving - still < 1, (still, moving)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve())

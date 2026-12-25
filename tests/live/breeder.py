"""Live trial: an animal breeder feeds the animals of a village (#366), and catches young ones for the pen (#365).

    python -B tests/live/breeder.py <folder with SocietySim.Cli.dll> [catch|herd|deer|fence|ajar]

There is a pen with a trough and three deer, and a chest with hay beside it. Nobody says which place is whose, and nobody
gives an order. They fill the trough, and again when the deer have eaten. Then the hay is gone, and they cut grass for more.

With "catch" the pen is empty, and young deer walk about outside. They bring two females and a male, and leave the others alone. The one
that is closest to the pen was let out of a trap by a player, and a trough for chickens stands beside the hay. They want neither.
With "herd" there are two ewes and a ram in the pen (#367). The calendar jumps a day at a time, and three become six.
With "fence" somebody leans on the fence from the inside and wants hay from the chest outside (#403). They go through the gate.
With "ajar" they think again about the way while they stand in the gate, and then a player leaves it open (#436). They shut it.
With "deer" there are two does and a buck. It goes on until one that was born in the pen has young, and until the herd stops growing.
"""
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/breeder", 47886
load.TRADES["breeder"] = ("villagersample:resident-hilda", "breeder", "Looking after animals")
X, Z, WIDE = 512034, 512014, 9  # The north-western corner of the pen.


def main(engine, catch, many, deer, fenced, ajar):
    s = Server(engine, HOME.with_name("breeder-ajar"), PORT + 90) if ajar else Server(engine, HOME.with_name("breeder-fence") if fenced else HOME.with_name("breeder-catch" if catch else "breeder-deer" if deer else "breeder-herd") if catch or many else HOME, PORT + (88 if fenced else 4 if catch else 86 if deer else 84 if many else 0))
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        # Deer and sheep sleep by day, and one that has fallen asleep goes on for up to 13 minutes. In the evening they are awake.
        s.do(f"time set {9 if catch else 18}", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        # A pen of rough wood with a gate to the east.
        fence = "roughhewnfence-oak-{}-free"
        for n in range(1, WIDE):
            for x, z, way in ((X + n, Z, "ew"), (X + n, Z + WIDE, "ew"), (X, Z + n, "ns"), (X + WIDE, Z + n, "ns")):
                s.host(f"set game:{fence.format(way)} {x},3,{z} {x},3,{z}")
        for x, z, way in ((X, Z, "es"), (X + WIDE, Z, "sw"), (X, Z + WIDE, "ne"), (X + WIDE, Z + WIDE, "nw")):
            s.host(f"set game:{fence.format(way)} {x},3,{z} {x},3,{z}")
        gate = (X + WIDE, 3, Z + 4)
        s.host("set game:roughhewnfencegate-oak-w-closed-free {0},{1},{2} {0},{1},{2}".format(*gate))
        trough = (X + WIDE - 2, 3, Z + 6)
        s.host("set game:trough-genericwood-large-head-north {0},{1},{2} {0},{1},{2}".format(*trough))
        s.host("set game:trough-genericwood-large-feet-north {0},{1},{2} {0},{1},{2}".format(trough[0], 3, trough[2] - 1))
        hay = (X + WIDE + 2, 3, Z + 7)
        s.host("set game:chest-east {0},{1},{2} {0},{1},{2}".format(*hay))
        for n, sex in enumerate(() if catch else ("female", "female", "male")):
            s.host(f"spawn {'deer-fallow-adult' if deer else 'sheep-bighorn-adult' if many else 'deer-fallow-baby'}-{sex} {X + 2 + 2 * n},3,{Z + 3}")  # Grown ones that the game puts there want nothing for days.
        at = lambda p: "{},{},{}".format(*p)
        for _ in range(12 if many else 2 if catch else 1):  # Three hungry fawns eat 24 before the trough is full.
            s.host(f"fill {at(hay)} drygrass:{64 if many or catch else 40}")
        food = lambda: sum((s.host("chest " + at(trough)) or {}).values())
        herd = lambda: s.host(f"herd {X + WIDE // 2 + 1},{Z + WIDE // 2 + 1} {WIDE / 2}")  # Nothing that stands outside at the fence.
        assert food() == 0 and len(herd()) == (0 if catch else 3), (food(), herd())
        if catch:
            # Three of each, so that some have to stay outside. They walk about where nothing keeps them.
            for k, sex in enumerate(("female", "male")):
                for n in range(3):
                    s.host(f"spawn deer-fallow-baby-{sex} {512050 + 3 * n},3,{511995 + 4 * k}")
            small = f"{hay[0] + 1},3,{hay[2] + 2}"
            s.host(f"set game:trough-genericwood-small-ns {small} {small}")
            theirs = s.host(f"spawn deer-fallow-baby-female {X + WIDE + 5},3,{Z + 2} released")
        who = load.hire(s, "breeder", (512060, 3, 512021))
        s.do("villagepact keep breeder 32", "breeder 32")
        s.host(f"move {FOUNDER} 512050,30,512040")
        s.host(f"mode {FOUNDER} Spectator")
        last, began = "", time.monotonic()

        def see(done, seconds, what):
            def look():
                nonlocal last
                s.healthy()
                p = next(p for p in s.host("people") if p["Id"] == who)
                line = f"{p['Now']['activity']} {p['Pack'] or ''} | in the trough {food()} | {len(herd())} animals in the pen"
                if line != last:
                    print(f"  {time.monotonic() - began:4.0f} s  {line} {p['Now'].get('breederProblem') or ''}", flush=True)
                    last = line
                return done(p)
            return wait(look, seconds, what, 1)
        if catch:
            kinds = lambda: sorted(a["Code"].split(":")[-1] for a in herd())
            want = ["deer-fallow-baby-female", "deer-fallow-baby-female", "deer-fallow-baby-male"]
            see(lambda p: len(herd()) >= 1, 600, "the first young deer in the pen")
            print(f"PASS they caught one by themselves: {kinds()}", flush=True)
            see(lambda p: len(herd()) >= 3, 1200, "a small herd")
            assert kinds() == want, kinds()
            assert s.host("there " + theirs)["Alive"] and theirs not in {str(a["Id"]) for a in herd()}, "They took the one that a player let out."
            print("PASS two females and a male are in the pen, and not the one that a player let out", flush=True)
            see(lambda p: food() >= 32, 300, "the trough to be filled")
            until = time.monotonic() + 150
            see(lambda p: time.monotonic() > until, 200, "nothing more to happen")
            assert kinds() == want, kinds()
            assert not s.host("chest " + small), "Something is in the trough for chickens."
            print("PASS they feed the herd, leave the others outside alone, and nobody left the pen", flush=True)
            s.healthy()
            s.stop()
            return
        see(lambda p: food() >= 32, 240, "the trough to be filled")
        print(f"PASS they filled the trough by themselves: {food()} dry grass", flush=True)
        if many:
            old, day, shown, days = {a["Id"] for a in herd()}, time.monotonic(), None, 0

            def grown(p):
                nonlocal day, shown, days
                now = herd()
                line = ", ".join(f"{a['Code'].split('bighorn-')[-1].split('fallow-')[-1]} g{a['Generation']} {a['Eaten']:.0f}{' pregnant' if a['Pregnant'] else ''}" for a in now)
                if line != shown:
                    print(f"  {time.monotonic() - began:4.0f} s  day {days}: {line}", flush=True)
                    shown = line
                ewes = [a for a in now if "adult-female" in a["Code"] and a["Id"] in old]
                # Whoever waits for a lamb does not need the days between. The others need time to eat.
                if time.monotonic() - day > (4 if ewes and all(a["Pregnant"] for a in ewes) else 20):
                    s.do("time set 18", "time set")  # Of the next day.
                    day, days = time.monotonic(), days + 1
                    if days % 8 == 0:  # Nothing grows on this field.
                        for _ in range(1 + len(now) // 3):
                            if sum(s.host("chest " + at(hay)).values()) < 640:  # There is room for one more.
                                s.host(f"fill {at(hay)} drygrass:64")
                return any(a["Generation"] >= 2 for a in now) if deer else len(now) >= 6
            see(grown, 4500, "young of one that was born here" if deer else "six sheep in the pen")
            now = herd()
            if deer:
                assert all(a["Generation"] >= 1 for a in now if a["Id"] not in old), now
                print(f"PASS after {days} days one that was born in the pen has young of its own. {len(now)} are there", flush=True)
                # They fill the trough no more when ten are there. What a doe carries already still comes.
                most, still, before = 0, days, {a["Id"] for a in now}

                def enough(p):
                    nonlocal most, still, before
                    grown(p)
                    here = {a["Id"] for a in herd()}
                    if here - before:
                        still = days
                    before, most = here, max(most, len(here))
                    return len(here) >= 10 and days - still >= 45  # Twice as long as a doe carries.
                see(enough, 4500, "the herd to stop growing")
                assert most <= 14, most
                print(f"PASS the herd stops at {most}. For 45 days no other one was born", flush=True)
                s.healthy()
                s.stop()
                return
            assert old <= {a["Id"] for a in now}, "one of the first three is gone"
            assert all(a["Generation"] >= 1 for a in now if a["Id"] not in old), now
            print(f"PASS after {days} days three have become {len(now)}, the first ones are still there, and the young ones are tamer", flush=True)
            s.healthy()
            s.stop()
            return
        see(lambda p: not (p["Pack"] or {}).get("drygrass"), 60, "them to be done")
        if ajar:
            doorway = at(gate)
            stands = lambda: s.host(f"cells {doorway} {doorway}")[doorway]  # noqa: E731
            assert "closed" in stands(), stands()
            # A gate that belongs to no pen, and that a player has left open.
            garden = "512056,3,512026"
            for z, what in ((512025, "roughhewnfence-oak-ns-free"), (512026, "roughhewnfencegate-oak-w-opened-free"), (512027, "roughhewnfence-oak-ns-free")):
                s.host(f"set game:{what} 512056,3,{z} 512056,3,{z}")
            for turn in range(2):
                s.host(f"waver {who}")
                s.host(f"fill {at(hay)} drygrass:40")
                s.host("set game:air {0},{1},{2} {0},{1},{2}".format(*trough))
                s.host("set game:trough-genericwood-large-head-north {0},{1},{2} {0},{1},{2}".format(*trough))
                see(lambda p: food() >= 32 and not (p["Pack"] or {}).get("drygrass"), 240, "the trough to be filled again")
                wait(lambda: s.host("waver"), 30, "them to think again in the gate", 1)
                began_shut = time.monotonic()
                see(lambda p: "closed" in stands(), 60, "the gate to be shut")
                print(f"PASS they changed their plan in the gate, and it is shut {time.monotonic() - began_shut:.0f} s after the work", flush=True)
            s.host(f"set {stands().replace('closed', 'opened')} {doorway} {doorway}")
            assert "opened" in stands()
            left = time.monotonic()
            see(lambda p: "closed" in stands(), 90, "somebody to shut the gate that a player left open")
            print(f"PASS a player left the gate of the pen open, and it was shut after {time.monotonic() - left:.0f} s", flush=True)
            assert "opened" in s.host(f"cells {garden} {garden}")[garden], "They shut a gate that belongs to no pen."
            assert len(herd()) == 3, herd()
            print("PASS a gate that belongs to no pen is still as a player has left it, and the three animals are there", flush=True)
            # One of the herd stands in the open gate. Whoever shuts it sends it back in, from whatever side they come.
            for turn in range(3):
                one = herd()[turn % 3]["Id"]
                s.host(f"against {one} {gate[0] + .5} 3 {gate[2] + .5}")
                s.host(f"set {stands().replace('closed', 'opened')} {doorway} {doorway}")
                see(lambda p: "closed" in stands(), 90, "somebody to shut the gate behind the animal")
                assert len(herd()) == 3, f"One of the herd is outside: {herd()}"
            print("PASS three times an animal stood in the open gate, and it is back in the pen", flush=True)
            # Somebody breaks the fence, so this is no pen any more. Nobody goes to its gate again and again.
            s.host(f"set {stands().replace('closed', 'opened')} {doorway} {doorway}")
            s.host(f"set game:air {X},3,{Z + 5} {X},3,{Z + 6}")
            time.sleep(40)
            seen = []
            until = time.monotonic() + 40
            while time.monotonic() < until:
                seen += [p["Now"]["activity"] for p in s.host("people")]
                time.sleep(1)
            assert not any("shut a gate" in (a or "") for a in seen), sorted(set(map(str, seen)))
            print("PASS nobody goes to the gate of what is no pen any more", flush=True)
            s.healthy()
            s.stop()
            return
        if fenced:
            for turn in range(3):
                s.host(f"fill {at(hay)} drygrass:40")
                s.host("set game:air {0},{1},{2} {0},{1},{2}".format(*trough))
                s.host("set game:trough-genericwood-large-head-north {0},{1},{2} {0},{1},{2}".format(*trough))
                there = X + WIDE + .1, Z + 6.5 + turn % 2
                s.host(f"against {who} {there[0]} 3 {there[1]}")
                spot = see(lambda p: p, 5, "them to stand there")
                assert int(spot["X"]) == X + WIDE and spot["X"] < X + WIDE + .4, spot  # In the fence's own cell, on the inner side.
                see(lambda p: (p["Pack"] or {}).get("drygrass"), 90, "them to get hay from outside")
                see(lambda p: food() >= 32 and not (p["Pack"] or {}).get("drygrass"), 120, "the trough to be filled again")
            print("PASS three times somebody who leaned on the fence went round through the gate for hay", flush=True)
            s.healthy()
            s.stop()
            return
        full = food()
        see(lambda p: food() < full, 600, "the deer to eat")
        print("PASS the deer ate", flush=True)
        s.do("time add 14", "")  # The next morning.
        # The chest has nothing left for another load. They look for more themselves, on a meadow, because nothing grows on this field.
        s.host("set game:tallgrass-medium-free 512030,3,512036 512045,3,512043")
        s.host("set game:air {0},{1},{2} {0},{1},{2}".format(*trough))
        s.host("set game:trough-genericwood-large-head-north {0},{1},{2} {0},{1},{2}".format(*trough))
        see(lambda p: food() >= 16, 900, "the trough to be filled again")
        assert len(herd()) == 3, herd()
        print(f"PASS they fetched food for the animals, and nobody left the pen: {food()} dry grass", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), "catch" in sys.argv[2:], "herd" in sys.argv[2:] or "deer" in sys.argv[2:], "deer" in sys.argv[2:], "fence" in sys.argv[2:], "ajar" in sys.argv[2:])

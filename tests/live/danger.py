"""Live trial: what villagers do when something dangerous comes, and what is left of one who dies (#289, #293).

    python -B tests/live/danger.py <folder with SocietySim.Cli.dll> [hunt|kept|pen|baker|smith|far|door|lone [blocks to the east]|past [blocks behind them]]

A cook is at work when a drifter shows up beside them. They run into the closed hut that is a few steps away, and hide
there as long as it stands outside. The founder reads it once. When it is gone they go back and finish the same meal.
Then the hut is locked away behind a second drifter, and they run over open land. In the end one is killed: what they
carried lies on the ground, the body stays for a while, and the founder reads it once.

With "far" a bear comes again and again while somebody is far from home, and they have to get home before it is there (#356).
With "door" something stands in front of the only door of the closest house, and nobody runs there (#380).
With "lone" a wolf shows up close to somebody who is alone, from every side, with a hut close by (#387).
With "past" it is at their heels.
With "nap" a wolf sleeps beside the door of the closest house, or with "nap bear" a bear, and nobody runs past it (#387).
With "kept" something that does not mind a noise keeps four people in a hut by day (#450).
With "hunt" a drifter far away from the player goes after the villager by itself, without any setting (#290).
"""
import json
import math
from pathlib import Path
import re
import sys
import time

from load import hire
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/danger", 47836
AREA = "511960,1,511960 512110,20,512110"
PEN = (512048, 512013)
HUT = (512040, 512008)  # Its corner. Five by five, with the door in the middle of the south wall.
DRIFTER, WOLF, BEAR = "game:drifter-normal", "game:wolf-eurasian-adult-male", "game:bear-brown-adult-male"


def hunt(engine):
    s = Server(engine, HOME.with_name("danger-hunt"), PORT + 200)
    s.command = s.do
    try:
        s.start()
        kinds = int(re.search(r"(\d+) kinds of creatures hunt villagers here", s.text())[1])
        assert kinds > 20, kinds
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 17", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("peace")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host(f"move {FOUNDER} 512060,3,511992")  # Farther away than a drifter sees, and close enough that it stays in the world.
        p = next(p for p in s.host("people") if p["Id"] == cook)
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (p["X"] + 15, p["Z"]))
        began, off = time.monotonic(), []
        while time.monotonic() - began < 40:
            p, f = next(p for p in s.host("people") if p["Id"] == cook), s.host("there " + foe)
            if not f:
                break  # Too far from any player. The game takes it away then.
            off.append((round(time.monotonic() - began, 1), round(math.dist((p["X"], p["Z"]), (f["X"], f["Z"])), 1), round(f["X"], 1), round(f["Z"], 1), p["Now"]["activity"]))
            print("  %5.1f s, %4.1f blocks between them. It is at %s, %s. %s" % off[-1], flush=True)
            time.sleep(.5)
        gone = max(math.dist(off[0][2:4], o[2:4]) for o in off)  # It may wander back after it has lost sight of them.
        assert gone > 5 and any((a or "").startswith("Running from") for *_, a in off), off
        assert s.host("there " + cook)["Alive"]
        s.host("gone " + foe)
        people = [cook] + [hire(s, trade, (512062 + 2 * n, 3, 512021)) for n, trade in enumerate(("baker", "potter", "smith"))]
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host(f"move {FOUNDER} 512060,3,511992")
        time.sleep(5)
        middle = [p for p in s.host("people") if p["Id"] in people]
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (sum(p["X"] for p in middle) / 4, sum(p["Z"] for p in middle) / 4))
        began, close = time.monotonic(), {}
        while time.monotonic() - began < 40 and (f := s.host("there " + foe)):
            for p in s.host("people"):
                if p["Id"] in people:
                    shut = HUT[0] + 1 <= p["X"] <= HUT[0] + 4 and HUT[1] + 1 <= p["Z"] <= HUT[1] + 4
                    close.setdefault(p["Name"], []).append(99 if shut else round(math.dist((p["X"], p["Z"]), (f["X"], f["Z"])), 1))
            time.sleep(.5)
        print("  How close it was to each of them:", close, flush=True)
        there = {i: s.host("there " + i) for i in people}
        # It may catch up with one of them on the way and hit them once. In the end everybody is out of its reach.
        assert all(t and t["Alive"] and t["Health"] > 10 for t in there.values()) and all(len(c) > 12 and min(c[-10:]) > 3 for c in close.values()), there
        print("PASS with four of them and one door nobody stands and waits for it:", {n: min(c[8:]) for n, c in close.items()}, flush=True)
        print(f"PASS {kinds} kinds of creatures hunt villagers. This one went {gone:.0f} blocks after the cook, who ran", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def door(engine):
    """The closest house has its door on the other side, and something stands in front of it. Nobody runs there (#380)."""
    s = Server(engine, HOME.with_name("danger-door"), PORT + 600)
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host(f"move {FOUNDER} 512042,3,512040")
        time.sleep(20)  # Until the village knows the hut.
        now = lambda: next(p for p in s.host("people") if p["Id"] == cook)  # noqa: E731
        sill = HUT[0] + 2, HUT[1] + 5
        for n in range(4):
            s.host(f"bring {cook} %d,3,%d" % (HUT[0] + n, HUT[1] - 5 - n))
            foe = s.host(f"spawn {DRIFTER} %d,3,%d" % sill)
            s.host("still " + foe)
            began, off, seen = time.monotonic(), [], set()
            while time.monotonic() - began < 25:
                p, f = now(), s.host("there " + foe)
                off.append(round(math.dist((p["X"], p["Z"]), (f["X"], f["Z"])), 1))
                seen.add((p["Now"]["activity"] or "").split(" a surface")[0])
                time.sleep(.3)
            print(f"  From {off[0]} blocks away, never closer than {min(off)}, {off[-1]} in the end. {sorted(seen)}", flush=True)
            assert any("from" in a or "Looking out" in a for a in seen), f"They did not mind it: {seen}"  # At 13 blocks that is enough.
            assert min(off) > 5, f"They ran to the door where it stands: {off}"
            s.host("gone " + foe)
            time.sleep(4)
        print("PASS nobody runs to a door with something in front of it", flush=True)
        # Far enough from it, with that door as the only one, they do not start for it again and again. They calm down and go on.
        does = lambda: now()["Now"]["activity"] or ""  # noqa: E731
        s.host(f"bring {cook} %d,3,%d" % (HUT[0] + 2, HUT[1] - 4))
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % sill)
        s.host("still " + foe)
        wait(lambda: "from" in does(), 15, "them to be afraid", .2)

        def stands():
            before = now()
            time.sleep(1.5)
            return all(abs(now()[axis] - before[axis]) < .1 for axis in "XZ") and "Looking out" in does()
        wait(stands, 60, "them to stand still", .2)
        s.host(f"bring {cook} %d,3,%d" % (HUT[0] + 2, HUT[1] - 10))
        began, off, starts, last = time.monotonic(), [], 0, ""
        while "from" in (what := does()) or "Looking out" in what or time.monotonic() - began < 3:
            f = s.host("there " + foe)
            off.append(math.dist(((p := now())["X"], p["Z"]), (f["X"], f["Z"])))
            starts, last = starts + (what != last and what.startswith("Running")), what
            assert time.monotonic() - began < 140, f"After 140 s they are still afraid, {off[-1]:.0f} blocks away. They started {starts} times."
            time.sleep(.2)
        assert 12 <= min(off) and max(off) < 20, [round(o) for o in off]  # Farther away nothing keeps them from being calm.
        print(f"PASS somebody alone goes on after {time.monotonic() - began:.0f} s, {off[-1]:.0f} blocks from it", flush=True)
        s.host("gone " + foe)
        time.sleep(4)
        # With nothing at the door they do go in there.
        s.host(f"bring {cook} %d,3,%d" % (HUT[0] + 2, HUT[1] - 5))
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (HUT[0] + 2, HUT[1] - 14))
        s.host("still " + foe)
        wait(lambda: HUT[0] + 1 <= (p := now())["X"] <= HUT[0] + 4 and HUT[1] + 1 <= p["Z"] <= HUT[1] + 4, 25, "them to get into the hut", .3)
        print("PASS around the house and in through the door, when nothing is there", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def far(engine):
    s = Server(engine, HOME.with_name("danger-far"), PORT + 500)
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")  # Cooks, bakers and smiths wait for dry weather.
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.1", "0.1")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        s.host("rain 0")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host(f"move {FOUNDER} 512070,3,511995")
        me = lambda: s.host("there " + cook)
        came = []
        for n in range(8):
            side = 1 if n % 2 else -1
            # Nobody turns round in a doorway, so nobody is taken out of one.
            wait(lambda: "door" not in (next(p for p in s.host("people") if p["Id"] == cook)["Now"]["activity"] or ""), 60, "them to be through the door")
            s.host(f"bring {cook} 512092,3,512026")
            # It strolls up to them, and hunts by itself from where it sees them. A creature that is moved from outside forgets to
            # hunt, so a new one stands there after each step. Until they run they stay at their work.
            x, z, post = 512092 + 8, 512026 + side * 30, (512092.5, 512026.5)
            foe = s.host(f"spawn {BEAR} {x},3,{z}")
            began, close, before, hunts, ran = time.monotonic(), 99, me()["Health"], False, None
            while time.monotonic() - began < 90 and (f := s.host("there " + foe)):
                p = next((p for p in s.host("people") if p["Id"] == cook), None)
                if not p:
                    break  # Dead.
                off = math.dist((p["X"], p["Z"]), (f["X"], f["Z"]))
                close = min(close, off)
                if ran is None and (p["Now"]["activity"] or "").startswith("Running from"):
                    ran = off
                if not me()["Alive"] or HUT[0] < p["X"] < HUT[0] + 5 and HUT[1] < p["Z"] < HUT[1] + 5:
                    break
                if ran is None and math.dist((p["X"], p["Z"]), post) > 2:
                    s.host(f"bring {cook} 512092,3,512026")
                hunts = hunts or off < 15.5
                if not hunts:
                    x, z = x + (p["X"] - x) / off * 1.5, z + (p["Z"] - z) / off * 1.5
                    s.host("gone " + foe)
                    foe = s.host(f"spawn {BEAR} {int(x)},3,{int(z)}")
                time.sleep(.4)
            p = me()
            came.append((round(time.monotonic() - began), round(ran or 0), round(close), before - p["Health"], p["Alive"]))
            print("  After %d s. They ran when it was %d blocks away, it never came closer than %d, %.0f health lost, alive: %s" % came[-1], flush=True)
            s.host("gone " + foe)
            if not p["Alive"]:
                break
            time.sleep(8)
        assert len(came) == 8 and sum(lost > 0 for *_, lost, _ in came) <= 1, came
        print("PASS a bear came eight times while somebody was far from home, and they got away", flush=True)

        # One that sleeps in the open is not penned in. Nobody goes near it.
        s.do("villagepact keep 1", "The village keeps")
        s.host(f"bring {cook} 512060,3,512021")
        spot = (512068, 512021)
        foe = s.host(f"spawn {BEAR} %d,3,%d" % spot)
        began, near = time.monotonic(), []
        while (at := time.monotonic() - began) < 200:
            s.host(f"bring {foe} %d,3,%d" % spot)
            p = me()
            if at > 60:
                near.append(math.dist((p["X"], p["Z"]), spot))
            assert p["Alive"], at
            time.sleep(.5)
        print(f"  A bear slept for 200 s at the place where they work. Nobody came closer than {min(near):.0f} blocks", flush=True)
        assert min(near) > 9, sorted(near)[:5]
        print("PASS nobody goes near a bear that sleeps in the open", flush=True)
        s.host("gone " + foe)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def pen(engine):
    s = Server(engine, HOME.with_name("danger-pen"), PORT + 100)
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        for hut in (HUT, PEN):
            s.do("testsite hut:%d,%d" % hut, "Site ready.")
        s.host("peace")
        s.host("rain 0")
        people = [hire(s, trade, (512060 + 2 * n, 3, 512021)) for n, trade in enumerate(("cook", "baker", "smith"))]
        s.host(f"move {FOUNDER} 512050,3,512040")
        s.do("villagepact keep 1", "The village keeps")
        now = lambda: {p["Name"]: p for p in s.host("people") if p["Id"] in people}
        # #309. Whoever runs inside can still be in the doorway when the door is shut. They open it, and shut it behind them.
        sill = (HUT[0] + 2, HUT[1] + 4)
        for who in people:
            stands = lambda: next((int(p["X"]), int(p["Z"])) for p in s.host("people") if p["Id"] == who)
            for _ in range(5):  # On a busy computer they may have left it before anybody looks.
                s.host(f"bring {who} {sill[0]},3,{sill[1]}")
                if there := stands() == sill:
                    break
            assert there, stands()
            began = time.monotonic()
            wait(lambda: stands() != sill, 45, "them to leave the doorway", .5)
            time.sleep(3)
        print(f"PASS three people came out of a doorway that was shut, the last one after {time.monotonic() - began - 3:.0f} s", flush=True)
        afraid = lambda p: (p["Now"]["activity"] or "").startswith(("Running from", "Hiding from", "Looking out", "Nowhere to"))
        within = lambda p, hut: hut[0] < p["X"] < hut[0] + 5 and hut[1] < p["Z"] < hut[1] + 5
        wait(lambda: not any(within(p, PEN) for p in now().values()), 60, "the shed to be empty")
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (PEN[0] + 2, PEN[1] + 2))
        began, seen, last, starts = time.monotonic(), [], {}, []
        while (at := time.monotonic() - began) < 130:
            for name, p in now().items():
                off = math.dist((p["X"], p["Z"]), (PEN[0] + 2.5, PEN[1] + 2.5))
                if afraid(p) and not last.get(name, ("", False, 0))[1]:
                    starts.append((at, name, min(off, last.get(name, ("", False, off))[2])))  # Between two looks they walk some blocks.
                seen.append((at, name, afraid(p), p["Now"]["job"], within(p, PEN)))
                if last.get(name, (None,))[0] != p["Now"]["activity"]:
                    print("  %5.1f s %s: %s, %.0f, %.0f" % (at, name, p["Now"]["activity"], p["X"], p["Z"]), flush=True)
                last[name] = p["Now"]["activity"], afraid(p), off
            assert within(s.host("there " + foe), PEN)
            time.sleep(1)
        fled = {n for at, n, a, *_ in seen if a}
        assert fled and not any(p for *_, p in seen), (fled, seen)
        # After a minute they only step back from whatever is less than four blocks away. Something that is free drives them off from 12.
        assert not any(off > 7 for at, _, off in starts if at > 75), starts
        back = {n for at, n, a, job, _ in seen if at > 100 and job not in ("", "done", "blocked", None)}
        assert back, seen[-9:]
        print(f"PASS a drifter shut in between them: {', '.join(sorted(fled))} ran, nobody ran into the shed where it is, and after a minute {', '.join(sorted(back))} went on with their work", flush=True)
        s.host("gone " + foe)

        smith = lambda: next(p for p in now().values() if p["Id"] == people[2])
        p, hidden = smith(), smith()["Name"]
        wolf = s.host(f"spawn {WOLF} %d,3,%d" % (p["X"] + 7, p["Z"]))
        wait(lambda: afraid(smith()), 20, hidden + " to run", .3)
        spot = "%d,3,%d" % (p["X"] + 8, p["Z"] + 3)
        hides = lambda: smith()["Now"]["activity"].startswith("Hiding")
        wait(lambda: s.host(f"bring {wolf} {spot}") and hides(), 60, hidden + " to hide", 1)
        # The wolf is still where they work, and too far away from the hut to be seen from there.
        began = time.monotonic()
        while time.monotonic() - began < 40:
            s.host(f"bring {wolf} {spot}")
            assert hides(), smith()
            time.sleep(2)
        hut = next(h for h in (HUT, PEN) if within(smith(), h))
        print(f"PASS {hidden} stays in a hut as long as the wolf is still where they work", flush=True)
        s.host("gone " + wolf)
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (hut[0] + 2, hut[1] + 2))
        began = time.monotonic()
        wait(lambda: not within(smith(), hut), 25, hidden + " to leave the hut", .3)
        print(f"PASS {hidden} hid in the hut, and left it {time.monotonic() - began:.0f} s after a drifter was in there too", flush=True)
        s.host("gone " + foe)
        s.healthy(but="interrupted specialist custody or position")  # They were put into the doorway in the middle of a step.
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def away(engine, trade):
    """Something keeps them inside until the bread has burned, or the copper on the anvil is cold."""
    s = Server(engine, HOME.with_name("danger-" + trade), PORT + (300 if trade == "baker" else 400))
    s.command = s.do
    begun, waits, why, left = dict(
        baker=("Baking spelt bread", 130, "The bread burned while I was away", "bread-spelt-charred"),
        smith=(r"Smithing copper . blow [5-9]", 100, "The copper went cold before I could forge it", "metalbit-copper"))[trade]
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        s.host("rain 0")
        who = hire(s, trade, (512060, 3, 512021))
        s.host(f"move {FOUNDER} 512050,3,512040")
        s.do("villagepact keep 2", "The village keeps")
        now = lambda: next(p for p in s.host("people") if p["Id"] == who)
        doing = lambda what: re.search(what, now()["Now"]["activity"] or "")
        wait(lambda: doing(begun), 1000, "work that cannot be left alone")  # A casting cools for minutes.
        p = now()
        foe = s.host(f"spawn {WOLF} %d,3,%d" % (p["X"] + 7, p["Z"]))
        def hides():  # A wolf that has lost sight of them wanders off, and then they go back to work.
            if doing("^(Hiding|Looking out)"):
                return True
            p = now()
            if not doing("^Running"):  # Nor is it put in front of somebody who runs already.
                s.host(f"bring {foe} %d,3,%d" % (p["X"] + 7, p["Z"]))
        wait(hides, 60, "them to hide", 3)
        began = time.monotonic()
        while time.monotonic() - began < waits:  # A new one every now and then. One that stays where it is is penned in.
            s.host("gone " + foe)
            foe = s.host(f"spawn {WOLF} %d,3,%d" % (HUT[0] - 5, HUT[1] + 2))
            time.sleep(20)
            assert doing("^(Hiding|Looking out)"), now()
        s.host("gone " + foe)
        back = time.monotonic()
        wait(lambda: now()["Now"]["result"] == "order returned", 90, "the order to end", .3)
        print(f"PASS after {time.monotonic() - back:.0f} s the order has ended:", now()["Now"]["activity"], flush=True)
        assert why in s.text(), "They did not say why."
        goods = s.host("chests 512020,1,511990 512090,9,512060")
        assert goods.get(left), goods
        if trade == "baker":  # What is lost is lost, and the chest had enough for one more only without the fire.
            s.host("fill 512059,3,512020 firewood:12 flour-spelt:4")
        else:  # The nuggets are copper bits now, and the next piece is made of those.
            assert s.host("chests 512072,3,512027 512072,3,512027").get(left) == 20, "The copper bits are not where the nuggets were."
            s.host("fill 512072,3,512027 firewood:4 charcoal:20")
        def awake():
            if doing("^(Walking to bed|Sleeping)"):  # It has become evening meanwhile.
                s.do("time set 7")
        wait(lambda: awake() or doing(begun), 1600, "the next order to get as far")  # An empty firepit burns on for up to eight minutes, and cools for some more.
        def delivered():
            awake()
            return now()["Now"]["result"] == "deposit completed"
        wait(delivered, 300, "the next order to be done", 3)
        print(f"PASS {goods[left]} {left} in the chests, and the next order went well: {now()['Now']}", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def lone(engine, away="", run="0", nature="slow", off="7"):
    """Somebody alone, a hut close by with one door, and a wolf that shows up from every side. How often do they get in (#387)?"""
    s = Server(engine, HOME.with_name("danger-lone" + away + run.strip("0")), PORT + 700 + int(away or 0) + int(run))
    far, rounds = (int(away),) if int(away or 0) else (9, 16), 8 if int(away or 0) else 16
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time setmonth jan")  # When it is cold a wolf hunts from 25 blocks and not from 15, and does not give up so soon.
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host(f"nature {cook} {nature}")  # Slow people got bitten five times as often (#390).
        s.host(f"mode {FOUNDER} Spectator")
        s.host(f"move {FOUNDER} 512050,40,512060")
        time.sleep(20)  # Until the village knows the hut.
        now = lambda: next((p for p in s.host("people") if p["Id"] == cook), None)  # noqa: E731
        within = lambda p: HUT[0] < p["X"] < HUT[0] + 5 and HUT[1] < p["Z"] < HUT[1] + 5  # noqa: E731
        door = HUT[0] + 2.5, HUT[1] + 5.5
        safe, clear, rows, hunts = 0, 0, [], 0
        for n in range(rounds):
            east, turn = far[n // 8], (n % 8 + .5) * math.pi / 4
            start = HUT[0] + 2 + east, HUT[1] + 8 + east // 2
            s.host("heal")
            s.host(f"bring {cook} %d,3,%d" % start)
            wait(lambda: (p := now()) and math.dist((p["X"], p["Z"]), start) < 4, 10, "them to stand there", .1)
            foe = s.host(f"spawn {WOLF} %d,3,%d" % (start[0] + round(int(off) * math.cos(turn)), start[1] + round(int(off) * math.sin(turn))))
            began, end, least, bites, where = time.monotonic(), "still out there", 99, 0, []
            nearest, came = 99, 0
            while time.monotonic() - began < 25:
                p, body, it = now(), s.host("there " + cook), s.host("there " + foe)
                assert p and body, "They died, so nobody is left to try it with."
                if body["Health"] < 19:  # Healed at once, so that one of them can do every round. The third bite would kill.
                    bites += round((20 - body["Health"]) / 8)
                    where.append(round(math.dist((p["X"], p["Z"]), door)))
                    s.host("heal")
                if it and end != "inside":
                    nearest = min(nearest, math.dist((body["X"], body["Z"]), (it["X"], it["Z"])))
                    came = max(came, math.dist((it["X"], it["Z"]), start) - int(off), int(off) - math.dist((it["X"], it["Z"]), start))
                least = min(least, math.dist((p["X"], p["Z"]), door))
                if within(p) and end != "inside":
                    end, began = "inside", time.monotonic() - 21  # Whether it comes in too.
                time.sleep(.1)
            s.host("gone " + foe)
            safe += end == "inside"
            clear += end != "inside" and not bites
            hunts += nearest < 2 or came >= 9  # Often it gives up at once.
            rows.append((end, bites))
            print(f"  {n + 1}: a wolf from {n % 8 * 45 + 22} degrees, the door {math.dist(start, door):.0f} blocks away: {end}, {bites} bites, never closer to the door than {least:.0f}, bitten that far from it: {where}", flush=True)
            wait(lambda: not re.match("Running|Hiding|Looking|Nowhere|Shouting", now()["Now"]["activity"] or ""), 60, "them to calm down", .5)
        dead = sum(b > 2 for _, b in rows)
        print(f"{safe} of {rounds} got inside, {sum(b for _, b in rows)} bites, and {dead} would be dead. The wolf came after them {hunts} times", flush=True)
        assert hunts >= rounds // 2, f"The wolf hunted in {hunts} of {rounds} rounds only, so this shows nothing."
        # With the wolf between them and the hut, or close enough to cut them off, they run the other way, also out of the village (#398).
        assert dead <= rounds // 8 and safe + clear >= rounds * .8, rows
        print(f"PASS somebody alone gets into the hut {safe} times out of {rounds}, gets away {clear} times, and {dead} would be dead", flush=True)
        middle = 512050, 512016
        s.host(f"bring {cook} %d,3,%d" % (middle[0] + 85, middle[1]))
        home = lambda: (p := now()) and max(abs(p["X"] - middle[0]), abs(p["Z"] - middle[1])) < 48  # noqa: E731
        began = time.monotonic()
        wait(home, 240, "them to come home from outside the village", 1)
        print(f"PASS from 37 blocks outside the village they came home in {time.monotonic() - began:.0f} s", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def past(engine, gap="7", nature="easygoing", rounds=16):
    """Somebody runs for the only door with a wolf at their heels, and it is faster. How often does it bite before they are inside (#387)?"""
    s = Server(engine, HOME.with_name("danger-past" + gap), PORT + 800 + int(gap))
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host(f"nature {cook} {nature}")  # Otherwise a quick one gets away, and a slow one does not.
        s.host(f"mode {FOUNDER} Spectator")
        s.host(f"move {FOUNDER} 512050,40,512060")
        time.sleep(20)  # Until the village knows the hut.
        door = HUT[0] + 2.5, HUT[1] + 5.5
        within = lambda p: HUT[0] < p["X"] < HUT[0] + 5 and HUT[1] < p["Z"] < HUT[1] + 5  # noqa: E731
        now = lambda: next(p for p in s.host("people") if p["Id"] == cook)  # noqa: E731
        rows = []
        for n in range(rounds):
            side, off = ((-1, .1), (1, .1), (-.7, .7), (.7, .7))[n % 4], round(1.7 * int(gap)) + n // 4 % 4  # Here it gets to them right at the door.
            start = [math.floor(door[k] + 1 - k + (k and 1) + off * side[k]) for k in (0, 1)]
            behind = [math.floor(start[k] + .5 + int(gap) * side[k]) for k in (0, 1)]
            s.host("heal")
            s.host(f"bring {cook} %d,3,%d" % tuple(start))
            wait(lambda: math.dist((now()["X"], now()["Z"]), start) < 4, 10, "them to stand there", .1)
            foe = s.host(f"spawn {WOLF} %d,3,%d" % tuple(behind))
            began, bites, turned, least, inside = time.monotonic(), 0, 0, 99, False
            while time.monotonic() - began < 20 and not inside:
                p, body = now(), s.host("there " + cook)
                s.host("there " + foe)  # For whoever reads the log.
                if body["Health"] < 19:  # Healed at once, so that one of them can do every round. The third bite would kill.
                    bites += round((20 - body["Health"]) / 8)
                    s.host("heal")
                far = math.dist((p["X"], p["Z"]), door)
                least, inside = min(least, far), within(p)
                turned = max(turned, far - least)
                time.sleep(.05)
            took = time.monotonic() - began
            s.host("gone " + foe)
            rows.append((inside, bites, turned > 5))
            print(f"  {n + 1}: {off} blocks from the door: {'inside' if inside else 'still out there'} after {took:.0f} s, {bites} bites, closest {least:.0f}, turned away for {turned:.0f} blocks", flush=True)
            wait(lambda: not re.match("Running|Hiding|Looking|Nowhere|Shouting", now()["Now"]["activity"] or ""), 90, "them to calm down", .5)
        dead = sum(bites > 2 or not inside for inside, bites, _ in rows)
        print(f"{dead} of {rounds} would be dead or still out there, {sum(t for *_, t in rows)} turned away, {sum(b for _, b, _ in rows)} bites", flush=True)
        assert sum(b for _, b, _ in rows), "It never bit anybody, so this shows nothing."
        assert dead <= rounds // 8 and not any(t for *_, t in rows), rows
        print("PASS with a wolf at their heels they go on to the door", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def nap(engine, kind="wolf", nature="easygoing", rounds=8):
    """A wolf or a bear sleeps beside the only door, and somebody stands a few steps from it (#387)."""
    s = Server(engine, HOME.with_name("danger-nap" + kind), PORT + 850 + (kind == "bear"))
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 11", "time set")  # Both sleep in the middle of the day.
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host(f"mode {FOUNDER} Spectator")
        s.host(f"move {FOUNDER} 512050,40,512060")
        s.host(f"nature {cook} {nature}")
        time.sleep(20)  # Until the village knows the hut.
        now = lambda: next(p for p in s.host("people") if p["Id"] == cook)  # noqa: E731
        rows = []
        for n in range(rounds):
            side = 1 if n % 2 else -1
            # Less than eight steps from the room, so that whatever is after them would make them run for it. But not so close that they
            # are at the door before it, because then they go in (#380).
            start, there = (HUT[0] + 2 + 4 * side, HUT[1] + 8 + n // 2 % 2), (HUT[0] + 2 - 2 * side, HUT[1] + 6)
            s.host("heal")
            s.host(f"bring {cook} %d,3,%d" % start)
            wait(lambda: math.dist((now()["X"], now()["Z"]), start) < 3, 10, "them to stand there", .1)
            foe = s.host(f"spawn {BEAR if kind == 'bear' else WOLF} %d,3,%d asleep" % there)
            began, nearer, woke, bites, ran, first, inside = time.monotonic(), 0, False, 0, False, None, False
            while time.monotonic() - began < 12:
                p, body, it = now(), s.host("there " + cook), s.host("there " + foe)
                off = math.dist((p["X"], p["Z"]), (it["X"], it["Z"]))
                first = off if first is None else first
                woke = woke or not s.host("asleep " + foe)
                if not woke:
                    nearer = max(nearer, first - off)
                inside = inside or HUT[0] < p["X"] < HUT[0] + 5 and HUT[1] < p["Z"] < HUT[1] + 5
                ran = ran or (p["Now"]["activity"] or "").startswith("Running from")
                if body["Health"] < 19:
                    bites += 1
                    s.host("heal")
                time.sleep(.1)
            s.host("gone " + foe)
            rows.append((ran, nearer > 2 or inside, woke, bites))
            print(f"  {n + 1}: {first:.0f} blocks from it, {'ran' if ran else 'did not run'}, came {nearer:.1f} blocks nearer, {'went inside, ' if inside else ''}{'it woke' if woke else 'it slept on'}, {bites} bites", flush=True)
            wait(lambda: not re.match("Running|Hiding|Looking|Nowhere|Shouting", now()["Now"]["activity"] or ""), 90, "them to calm down", .5)
        print(f"{sum(near for _, near, *_ in rows)} of {rounds} went to it, it woke {sum(woke for *_, woke, _ in rows)} times", flush=True)
        assert sum(ran for ran, *_ in rows) >= rounds * .75, "They were not afraid of it, so this shows nothing."
        if kind == "bear":  # It gets up for anybody that close. So it only counts whether they get away from it, inside or outside.
            assert sum(woke for *_, woke, _ in rows) > rounds // 2 and all(bites < 2 for *_, bites in rows), rows
            print(f"PASS a bear beside the door gets up in {sum(woke for *_, woke, _ in rows)} of {rounds} rounds, and bites {sum(bites for *_, bites in rows)} times", flush=True)
            s.healthy()
            s.stop()
            return
        assert sum(woke for *_, woke, _ in rows) <= rounds // 4, "It did not sleep, so this shows nothing."
        assert not any(near for _, near, *_ in rows), rows
        print(f"PASS nobody runs past a sleeping {kind} into the closest house", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def kept(engine, how=""):
    """What no noise drives away keeps four people in a hut by day. They go for a weak one together, and leave a strong one alone (#450).
    With two there are two of them side by side. With far it stands on a pillar where nobody gets to."""
    s = Server(engine, HOME.with_name("danger-kept" + how), PORT + 900 + dict(two=20, far=40).get(how, 0))
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.host(f"mode {FOUNDER} Creative")
        s.do("time set 8", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        people = [hire(s, trade, (512062 + 2 * n, 3, 512021)) for n, trade in enumerate(("cook", "baker", "potter", "smith"))]
        for n, i in enumerate(people):
            s.host(f"bring {i} {HUT[0] - 1 + 2 * n},3,{HUT[1] + 8}")
        s.host(f"move {FOUNDER} {HUT[0] + 2},3,{HUT[1] - 6}")  # So close that the game does not take it away.
        told = lambda word: [h["Say"] for h in s.host("heard " + FOUNDER) if word in (h.get("Say") or "")]
        said = lambda: told("that kept them inside")

        def watch(kind, until, most):
            foe, began, last = s.host(f"spawn {kind} {HUT[0] + 2},3,{HUT[1] + 15}"), time.monotonic(), None
            s.host("still " + foe)  # It stays where it is, so that every run is the same.
            while time.monotonic() - began < most:
                f, now = s.host("there " + foe), {p["Name"]: p["Now"]["activity"] for p in s.host("people") if p["Id"] in people}
                off = {i: s.host("there " + i) for i in people}
                assert all(o and o["Alive"] for o in off.values()), off
                if now != last:
                    last = now
                    print(f"  {time.monotonic() - began:4.0f} s: {round(f['Health'], 1) if f else 'gone'} {now}", flush=True)
                if until(f, now):
                    return time.monotonic() - began, {i: round(o["Health"], 1) for i, o in off.items()}, foe
                time.sleep(1)
            return None, None, foe
        if how == "two":
            other = s.host(f"spawn game:bowtorn-surface {HUT[0] + 6},3,{HUT[1] + 16}")
            s.host("still " + other)
            both = lambda f, now: (not f or not f["Alive"]) and not ((o := s.host("there " + other)) and o["Alive"])  # noqa: E731
            took, health, _ = watch("game:bowtorn-surface", both, 260)
            assert took and took > 85 and len(said()) == 1 and len(told(" killed ")) == 2, (took, said(), told(" killed "))
            print(f"PASS both were dead after {took:.0f} s. Their health: {health}", said() + told(" killed "), flush=True)
            s.healthy()
            return
        if how == "far":
            x, z = HUT[0] + 2, HUT[1] + 15
            s.host(f"set rock-granite {x - 1},3,{z - 1} {x + 1},6,{z + 1}")
            foe, began, last, out, back = s.host(f"spawn game:bowtorn-surface {x},7,{z}"), time.monotonic(), None, [], None
            s.host("still " + foe)
            while time.monotonic() - began < 330:
                now = {p["Name"]: p["Now"]["activity"] for p in s.host("people") if p["Id"] in people}
                goes, t = any("Going for" in (a or "") for a in now.values()), time.monotonic() - began
                if now != last:
                    last = now
                    print(f"  {t:4.0f} s: {now}", flush=True)
                if goes and (not out or back):
                    out.append(round(t))
                    back = None
                if out and not goes and not back and all(re.search("Hiding", a or "") for a in now.values()):
                    back = round(t)
                assert all((o := s.host("there " + i)) and o["Alive"] for i in people)
                time.sleep(1)
            assert len(out) == 2 and back and out[1] - out[0] > 175 and len(said()) == 1 and s.host("there " + foe), (out, back, said())
            print(f"PASS they went after {out[0]} s, came back together, tried again three minutes later at {out[1]} s, and said it once", said(), flush=True)
            s.healthy()
            return
        took, health, _ = watch("game:bowtorn-surface", lambda f, now: not f or not f["Alive"], 240)
        assert took and len(said()) == 1 and told(" killed "), (took, said(), told(" killed "))
        assert took > 85, "They went before it had kept them inside for a minute and a half."
        print(f"PASS it was dead after {took:.0f} s. Their health: {health}", said() + told(" killed "), flush=True)
        wait(lambda: not any(re.search("Hiding|Running", p["Now"]["activity"] or "") for p in s.host("people") if p["Id"] in people), 30, "them to stop hiding")
        print("PASS nobody hides any more", flush=True)
        s.host("heal")
        s.host(f"calm {HUT[0]},{HUT[1]} 100")
        took, _, foe = watch("game:bowtorn-corrupt", lambda f, now: len(said()) > 1, 150)
        assert took is None and s.host("there " + foe), said()
        assert any(re.search("Hiding", p["Now"]["activity"] or "") for p in s.host("people") if p["Id"] in people), "It was not there to hide from."
        print("PASS they leave a strong one alone, and stay inside", flush=True)
        s.host("gone " + foe)
        s.healthy()
        print("PASS the server ends and leaves no engine behind", flush=True)
    finally:
        s.stop()


def main(engine, what="", *more):
    if what in ("baker", "smith"):
        return away(engine, what)
    if what:
        return dict(hunt=hunt, kept=kept, pen=pen, far=far, door=door, lone=lone, past=past, nap=nap)[what](engine, *more)
    s, report = Server(engine, HOME, PORT), {"steps": []}
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")  # Cooks, bakers and smiths wait for dry weather.
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        cook = hire(s, "cook", (512060, 3, 512021))
        s.host("speed 0.5")
        s.host(f"move {FOUNDER} 512050,3,512040")
        began = time.monotonic()

        def now():
            p = next((p for p in s.host("people") if p["Id"] == cook), None)
            step = p and [p["Now"][k] for k in ("activity", "job", "result")]
            if step and (not report["steps"] or report["steps"][-1][1] != step):
                report["steps"].append((round(time.monotonic() - began, 1), step, round(p["X"], 1), round(p["Z"], 1)))
                print("  %5.1f s " % report["steps"][-1][0], step, report["steps"][-1][2:], flush=True)
            return p

        def does(what, seconds, start):
            return wait(lambda: p if (p := now()) and (p["Now"]["activity"] or "").startswith(what) else None, seconds, what, .3) if start else None

        def inside(p):
            return HUT[0] + 1 <= p["X"] <= HUT[0] + 4 and HUT[1] + 1 <= p["Z"] <= HUT[1] + 4

        def beside(p, away, off):
            """So many blocks from them, on the other side of that place."""
            dx, dz = p["X"] - away[0], p["Z"] - away[1]
            far = math.hypot(dx, dz) or 1
            return "%d,3,%d" % (p["X"] + dx / far * off, p["Z"] + dz / far * off)

        def told(word):
            return [h["Say"] for h in s.host("heard " + FOUNDER) if word in (h.get("Say") or "")]
        s.do("villagepact keep 1", "The village keeps")
        busy = does("Cooking", 240, True)
        spot = beside(busy, HUT, 7)
        foe = s.host(f"spawn {DRIFTER} " + spot)
        came = time.monotonic()
        does("Running from", 6, True)
        first = time.monotonic() - came
        # It would wander off by itself, and then nobody has to hide.
        hid = wait(lambda: s.host(f"bring {foe} {spot}") and does("Hiding from", 1, now()["Now"]["activity"].startswith("Hiding from")), 30, "Hiding from", .5)
        report["hid"] = [first, time.monotonic() - came, hid["X"], hid["Z"], hid["Pack"]]
        assert inside(hid), hid
        print(f"PASS the cook runs after {first:.1f} s and is inside after {report['hid'][1]:.1f} s", flush=True)
        for _ in range(12):
            s.host(f"bring {foe} 512044,3,512016")
            assert inside(now()), now()
            time.sleep(1)
        assert len(told(" runs from ")) == 1, told(" runs from ")
        print("PASS they stay inside while it stands outside, and the founder reads it once:", told(" runs from "), flush=True)
        s.host("gone " + foe)
        left = time.monotonic()
        done = wait(lambda: p if (p := now())["Now"]["result"] == "deposit completed" else None, 240, "the meal")
        report["done"] = [time.monotonic() - left, done["Pack"], s.host("chests " + AREA), s.host("fallen " + AREA)]
        assert not done["Pack"] and not report["done"][3] and any("bowl" in k or "pot" in k or "meal" in k for k in report["done"][2]), report["done"]
        print(f"PASS once it is gone they finish the same meal, {report['done'][0]:.0f} s later, and nothing lies around", flush=True)

        # In the open, with the drifter between them and the hut.
        p = now()
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (p["X"] + (HUT[0] - p["X"]) * .4, p["Z"] + (HUT[1] - p["Z"]) * .4))
        does("Running from", 6, True)
        at = s.host("there " + foe)
        p = wait(lambda: p if math.dist((p := now())["X"] and (p["X"], p["Z"]), (at["X"], at["Z"])) > 13 else None, 20, "them to get away", .3)
        assert not inside(p), p
        print(f"PASS with it in the way they run over open land, {math.dist((p['X'], p['Z']), (at['X'], at['Z'])):.0f} blocks from it", flush=True)
        s.host("gone " + foe)
        time.sleep(8)
        assert not (now()["Now"]["activity"] or "").startswith(("Running", "Hiding", "Looking", "Nowhere")), now()

        # Who is hurt runs too, and who dies leaves what they had.
        wolf = s.host(f"spawn {WOLF} " + beside(now(), HUT, 6))
        assert s.host(f"hurt {cook} 5 {wolf}")
        does("Running from", 4, True)
        time.sleep(1)  # The game lets nobody be hurt twice in the same moment.
        assert s.host(f"hurt {cook} 100 {wolf}")
        time.sleep(3)
        body = s.host("there " + cook)
        report["body"] = [body, s.host("fallen " + AREA), told(" died")]
        assert body and not body["Alive"] and len(told(" died")) == 1, report["body"]
        assert "population 0" in s.do("villagepact roster", "population")
        print("PASS the body stays, the founder reads it once, and nobody lives here any more:", report["body"][2], flush=True)
        s.healthy()
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

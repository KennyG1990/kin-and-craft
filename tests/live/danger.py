"""Live trial: what villagers do when something dangerous comes, and what is left of one who dies (#289, #293).

    python -B tests/live/danger.py <folder with SocietySim.Cli.dll> [hunt|pen|baker|smith]

A cook is at work when a drifter shows up beside them. They run into the closed hut that is a few steps away, and hide
there as long as it stands outside. The founder reads it once. When it is gone they go back and finish the same meal.
Then the hut is locked away behind a second drifter, and they run over open land. In the end one is killed: what they
carried lies on the ground, the body stays for a while, and the founder reads it once.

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
DRIFTER, WOLF = "game:drifter-normal", "game:wolf-eurasian-adult-male"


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
            s.host(f"bring {who} {sill[0]},3,{sill[1]}")
            stands = lambda: next((int(p["X"]), int(p["Z"])) for p in s.host("people") if p["Id"] == who)
            assert stands() == sill, stands()
            began = time.monotonic()
            wait(lambda: stands() != sill, 45, "them to leave the doorway", .5)
            time.sleep(3)
        print(f"PASS three people came out of a doorway that was shut, the last one after {time.monotonic() - began - 3:.0f} s", flush=True)
        afraid = lambda p: (p["Now"]["activity"] or "").startswith(("Running from", "Hiding from", "Looking out", "Nowhere to"))
        within = lambda p, hut: hut[0] < p["X"] < hut[0] + 5 and hut[1] < p["Z"] < hut[1] + 5
        wait(lambda: not any(within(p, PEN) for p in now().values()), 60, "the shed to be empty")
        foe = s.host(f"spawn {DRIFTER} %d,3,%d" % (PEN[0] + 2, PEN[1] + 2))
        began, seen, last = time.monotonic(), [], {}
        while (at := time.monotonic() - began) < 130:
            for name, p in now().items():
                seen.append((at, name, afraid(p), p["Now"]["job"], within(p, PEN)))
                if last.get(name) != p["Now"]["activity"]:
                    last[name] = p["Now"]["activity"]
                    print("  %5.1f s %s: %s, %.0f, %.0f" % (at, name, last[name], p["X"], p["Z"]), flush=True)
            assert within(s.host("there " + foe), PEN)
            time.sleep(1)
        fled = {n for at, n, a, *_ in seen if a}
        assert fled and not any(p for *_, p in seen), (fled, seen)
        assert not any(a for at, n, a, *_ in seen if at > 100), [x for x in seen if x[0] > 100]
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
        wait(lambda: doing(begun), 1600, "the next order to get as far")  # An empty firepit burns on for up to eight minutes, and cools for some more.
        def delivered():
            if doing("^(Walking to bed|Sleeping)"):  # It has become evening meanwhile.
                s.do("time set 7")
            return now()["Now"]["result"] == "deposit completed"
        wait(delivered, 300, "the next order to be done", 3)
        print(f"PASS {goods[left]} {left} in the chests, and the next order went well: {now()['Now']}", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


def main(engine, what=""):
    if what in ("baker", "smith"):
        return away(engine, what)
    if what:
        return dict(hunt=hunt, pen=pen)[what](engine)
    s, report = Server(engine, HOME, PORT), {"steps": []}
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.host(f"mode {FOUNDER} Survival")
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

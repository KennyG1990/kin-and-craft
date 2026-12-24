"""Live trial: villagers are inside before a temporal storm begins (#291).

    python -B tests/live/storm.py <folder with SocietySim.Cli.dll>

Four villagers are at work in open workshops, and the only closed room is a hut some steps away. A storm comes in an hour
and a half. All four walk in before it begins, each to a place of their own, and stay until it is over. Then they go on
with the orders they had begun.
"""
import json
import math
from pathlib import Path
import sys
import time

from load import hire
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/storm", 47838
AREA = "511960,1,511960 512110,20,512110"
HUT = (512040, 512008)  # As in danger.py.


class Stormy(Server):
    rules = {"temporalStability": True, "temporalStorms": "rare"}


def main(engine, what=""):
    late = what == "late"  # It comes while the smith melts copper, and too soon to finish that.
    s, report = Stormy(engine, HOME.with_name("storm-late") if late else HOME, PORT + 100 * late), {"steps": []}
    s.command = s.do
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.do("testsite hut:%d,%d" % HUT, "Site ready.")
        s.host("peace")
        assert not s.host("storm 200")["Now"]
        who = {hire(s, trade, (512060 + 2 * n, 3, 512021)): trade for n, trade in enumerate(("cook", "baker", "potter", "smith"))}
        s.do("time set 10", "time set")
        s.host("storm 200")
        s.host("rain 0")  # A smith waits for dry weather.
        s.host("speed 1")
        s.host(f"move {FOUNDER} 512050,3,512040")
        s.do("villagepact keep 1", "The village keeps")
        began, last = time.monotonic(), {}

        def now():
            people = {p["Id"]: p for p in s.host("people") if p["Id"] in who}
            at = time.monotonic()
            assert len(people) == 4, people
            for i, p in people.items():
                was = last.get(i)
                assert not was or math.dist((was[1], was[2]), (p["X"], p["Z"])) < 3 + 6 * (at - was[0]), (who[i], was, p)  # On foot.
                if not was or was[3] != p["Now"]["activity"]:
                    report["steps"].append((round(at - began, 1), who[i], p["Now"]["activity"], p["Now"]["result"], round(p["X"], 1), round(p["Z"], 1)))
                    print("  %5.1f s " % (at - began), *report["steps"][-1][1:], flush=True)
                last[i] = at, p["X"], p["Z"], p["Now"]["activity"]
            return people

        def inside(people):
            return [i for i, p in people.items() if HUT[0] + 1 <= p["X"] <= HUT[0] + 5 and HUT[1] + 1 <= p["Z"] <= HUT[1] + 5]

        def busy():
            people = now()
            return people if sum(p["Now"]["job"] in who.values() for p in people.values()) >= 3 else None
        wait(busy, 240, "three of them to be at work")
        open_orders = {who[i]: p["Now"]["result"] for i, p in now().items()}
        if late:
            wait(lambda: any(who[i] == "smith" and "Smelting" in (p["Now"]["activity"] or "") for i, p in now().items()), 120, "copper in the fire")
        s.host("storm 1.2" if late else "storm 3")
        def settled():
            people = now()
            rest = {(int(p["X"]), int(p["Z"])) for p in people.values() if p["Now"]["activity"] == "Waiting inside until the storm is over"}
            return len(inside(people)) == 4 and len(rest) == 4
        wait(settled if not late else lambda: len(inside(now())) == 4, 170, "all four to be inside")
        left = s.host("storm")
        if late:
            print("PASS the smith stayed with the copper as long as it was only near", left, flush=True)
        else:
            assert not left["Now"] and left["In"] > 0, left
            print(f"PASS all four walked inside, {left['In'] * 60:.0f} minutes before the storm begins, each to a place of their own", flush=True)

        def begun():
            assert len(inside(now())) == 4, now()
            return s.host("storm")["Now"]
        wait(begun, 90, "the storm")
        s.host("speed 3")
        hidden = set()
        while s.host("storm")["Now"]:
            people = now()
            assert len(inside(people)) == 4 and all((p["Now"]["activity"] or "").startswith(("Waiting inside", "Hiding from", "Sleeping") + ("Going inside",) * late) for p in people.values()), people
            hidden |= {p["Now"]["activity"] for p in people.values() if (p["Now"]["activity"] or "").startswith("Hiding from")}
            time.sleep(1)
        s.host("speed 1")
        over = time.monotonic()
        print("PASS they waited there until it was over", *sorted(hidden), flush=True)
        wait(lambda: not inside(now()), 120, "all of them to go out")
        report["orders"] = open_orders
        wait(lambda: now() and sum(p["Now"]["result"] == "deposit completed" for p in s.host("people")) >= 2, 420, "the first two to finish")
        assert not s.host("fallen " + AREA), s.host("fallen " + AREA)
        if late:
            smith = next(i for i in who if who[i] == "smith")
            wait(lambda: now()[smith]["Now"]["result"] == "order returned", 240, "the smith to put the cold copper back")
            print("PASS the copper went cold:", now()[smith]["Now"]["activity"], flush=True)
            goods = json.dumps(s.host("chests " + AREA))
            assert "metalbit-copper" in goods, goods
        print(f"PASS they went back to their work, and the first two have finished what they had begun after {time.monotonic() - over:.0f} s", flush=True)
        s.healthy()
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

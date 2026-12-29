"""#638: a smith in a community that nobody owns gets charcoal from the wood cutter.

    python -B tests/live/charcoal.py <engine folder> <saved world>

A smith comes to live in a camp where logs and copper lie in a chest. Nobody gives an order. The camp wants a smithy and a charcoal pit, the builder digs it, and the wood cutter fills it, lights
it and closes it with earth. Nobody touches it while it burns, nothing around it catches fire, and in the end the charcoal lies in a chest and the pit is empty again.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
from stew import around, teller

HOME, PORT, LOGS = ROOT / "run/charcoal", 48150, 64


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began = time.monotonic()
    clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        x, y, z, area = around(at)
        look = teller(s, at, began, "charcoal|firewood|earth|the pit|is full|could not|catch")
        people = lambda: near(s, at, 120)  # noqa: E731

        def goods(*kinds):
            all_of = Counter()
            for there in [s.host(f"chests {area}"), *[p["Pack"] or {} for p in people()]]:
                all_of.update({k: n for k, n in there.items() if k.startswith(kinds)})
            return all_of

        def calm():
            s.host(f"calm {x},{z} 100")
            s.host("fed 100")
            return look()
        chest = max(s.host(f"find {area} chest-"), key=lambda c: 16 - len(s.host(f"chest {c}")))
        s.host(f"fill {chest} log-placed-birch-ud:{LOGS} nugget-nativecopper:40")
        print(f"  {LOGS} logs lie at {chest}. A smith comes:", s.host(f"call smith {x},{z}"), flush=True)
        smiths = lambda: [p for p in people() if p["Now"]["trade"] == "Smith" and p["Home"]]  # noqa: E731
        wait(lambda: calm() and smiths(), 1200, "the smith to live there", 3)
        print(f"PASS after {clock()} {smiths()[0]['Name']}, a smith, lives there", flush=True)
        wait(lambda: calm() and "wants a charcoal pit" in s.text(), 7200, "somebody to think of a charcoal pit", 2)
        print(f"PASS after {clock()} the camp wants a charcoal pit", flush=True)
        there = lambda kind: s.host(f"find {area} {kind}")  # noqa: E731
        workers = Counter()

        def working():
            for name, now in calm().items():
                if (now or "").startswith("Working at the charcoal pit"):
                    workers[name] += 1
            return True
        wait(lambda: working() and there("charcoalpit"), 7200, "the fire to be laid", 2)
        fire = there("charcoalpit")[0]
        fx, fy, fz = map(int, fire.split(","))
        piles = there("groundstorage")
        assert len(piles) == 4, piles
        print(f"PASS after {clock()} four piles of firewood lie in the pit, and the fire is on top of them at {fire}. {dict(workers)} worked there", flush=True)
        box = f"{fx - 5},{fy - 1},{fz - 5} {fx + 5},{fy + 3},{fz + 5}"
        cover = [(fx + 1, fy, fz), (fx - 1, fy, fz), (fx, fy, fz + 1), (fx, fy, fz - 1), (fx, fy + 1, fz)]

        def ground():
            return {tuple(map(int, c.split(","))): b for c, b in s.host(f"cells {box}").items()}
        closed = lambda: all(re.match("(soil-|packeddirt$)", ground().get(c, "")) for c in cover)  # noqa: E731
        wait(lambda: working() and closed(), 600, "earth to lie on all of it", 1)
        lit = time.monotonic()
        before = ground()
        print(f"PASS after {clock()} earth lies on all of it", flush=True)
        # It burns for eighteen hours and a half.
        s.do("time calendarspeedmul 1", "1")
        touched = []

        def burning():
            now = calm()
            if there("charcoalpit"):
                touched.extend(n for n, a in now.items() if (a or "").startswith(("Working at the charcoal pit", "Taking out charcoal")))
                return False
            return True
        wait(burning, 3600, "it to burn out", 3)
        after = ground()
        lost = {c: (b, after.get(c)) for c, b in before.items() if after.get(c) != b and b != "charcoalpit" and not b.startswith(("groundstorage", "tallgrass", "flower", "soil-"))}
        assert there("charcoalpile-"), "It burnt out, and there is no charcoal"
        assert not lost and not touched and not there("fire"), (lost, touched, there("fire"))
        print(f"PASS after {clock()} it burnt for {time.monotonic() - lit:.0f} seconds. Nobody touched it, and nothing around it caught fire", flush=True)
        s.do("time calendarspeedmul 0.2", "0.2")
        wait(lambda: working() and not there("charcoalpile-") and goods("charcoal")["charcoal"] and not any("harcoal" in (a or "") for a in look().values()), 1800, "the charcoal to come home", 2)
        made, now = goods("charcoal")["charcoal"], ground()
        assert 12 <= made <= 32, made
        lies = [c for c in there("chest-") if any(k.startswith("charcoal") for k in s.host(f"chest {c}"))]
        assert "512321,118,511442" not in lies, "The charcoal lies in the chest of the builder, and nobody takes it out of there"  # Of saved-guest.
        assert not any(re.match("(soil-|packeddirt$)", now.get(c, "")) for c in cover), "Earth still lies on the pit"
        assert len(workers) == 1, workers
        print(f"PASS after {clock()} {made} pieces of charcoal lie in the chests, and the pit is empty for the next time", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

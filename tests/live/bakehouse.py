"""#622: a baker in a community that nobody owns gets a bakehouse, grinds grain, fetches water and bakes for everybody.

    python -B tests/live/bakehouse.py <engine folder> <saved world>

A baker comes to live in a camp where rye lies in a chest. Nobody gives an order. The camp wants a bakehouse, the builder puts it up with the quern and the oven that they
brought along, and the baker moves in. They grind the rye, fill their bucket at open water, and bake up to four loaves over one fire. In the end people eat the bread.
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

HOME, PORT, GRAIN = ROOT / "run/bakehouse", 48142, 64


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
        look = teller(s, at, began, "read|flour|rinding|water|oven|bucket|dough|bakehouse|is full|could not")
        people = lambda: near(s, at, 120)  # noqa: E731

        def goods(*kinds):
            """In chests and in packs."""
            all_of = Counter()
            for there in [s.host(f"chests {area}"), *[p["Pack"] or {} for p in people()]]:
                all_of.update({k: n for k, n in there.items() if k.startswith(kinds)})
            return all_of

        def fed():
            """Nobody is hungry before there is bread."""
            s.host(f"calm {x},{z} 100")
            return look()
        for c in s.host(f"find {area} chest-"):
            for kind in ("bread-", "flour-", "grain-"):
                s.host(f"take {c} {kind}")
        chest = max(s.host(f"find {area} chest-"), key=lambda c: 16 - len(s.host(f"chest {c}")))
        s.host(f"fill {chest} grain-rye:{GRAIN}")
        print(f"  {GRAIN} rye lies at {chest}. A baker comes:", s.host(f"call baker {x},{z}"), flush=True)
        bakers = lambda: [p for p in people() if p["Now"]["trade"] == "Baker" and p["Home"]]  # noqa: E731
        wait(lambda: fed() and bakers(), 1200, "the baker to live there", 3)
        baker = bakers()[0]["Name"]
        print(f"PASS after {clock()} {baker}, a baker, lives there", flush=True)
        wait(lambda: fed() and "wants a bakehouse" in s.text(), 3600, "somebody to think of a bakehouse", 2)
        print(f"PASS after {clock()} the camp wants a bakehouse", flush=True)
        there = lambda kind: s.host(f"find {area} {kind}")  # noqa: E731
        wait(lambda: fed() and there("quern-") and there("clayoven-"), 5400, "the quern and the oven to stand", 3)
        print(f"PASS after {clock()} the quern stands at {there('quern-')} and the oven at {there('clayoven-')}", flush=True)
        seen, others = {}, Counter()

        def baking():
            for name, now in fed().items():
                for what in ("Grinding rye", "Fetching water", "Baking rye bread"):
                    if (now or "").startswith(what):
                        seen.setdefault(what, clock())
                        if name != baker:
                            others[name] += 1
            return goods("bread-rye-perfect")
        wait(baking, 3600, "the first bread", 1)
        loaves = goods("bread-rye-perfect")["bread-rye-perfect"]
        assert {"Grinding rye", "Fetching water"} <= set(seen) and not others, (seen, others)
        assert loaves == 4, f"{loaves} loaves came out of the oven at one time"
        assert not goods("bread-rye-charred", "bread-rye-partbaked", "dough-"), goods("bread-", "dough-")
        print(f"PASS after {clock()} 4 loaves came out of the oven at one time: {seen}. Left: {dict(goods('grain-', 'flour-'))}", flush=True)
        wait(lambda: baking() and goods("bread-rye-perfect")["bread-rye-perfect"] >= 8, 1800, "bread for more people", 1)
        gone = GRAIN - sum(goods("grain-", "flour-", "bread-rye-perfect").values())
        assert 0 <= gone <= 4, (gone, goods("grain-", "flour-", "bread-"))
        print(f"PASS after {clock()} there is bread for everybody, and every grain is accounted for: {dict(goods('grain-', 'flour-', 'bread-'))}", flush=True)
        s.host("fed 40")
        ate = set()
        wait(lambda: ate.update(n for n, a in look().items() if (a or "").startswith("Eating") and "read" in a) or len(ate) >= 2, 1200, "people to eat the bread", .5)
        print(f"PASS after {clock()} {sorted(ate)} eat it", flush=True)
        # What somebody left in the oven who died in the middle of it.
        oven = there("clayoven-")[0]
        wait(lambda: fed() and not any("read" in (a or "") for a in look().values()), 600, "nobody to bake", .5)
        for c in there("chest-"):
            s.host(f"take {c} bread-")
        s.host(f"fill {oven} bread-rye-charred:1")
        s.host(f"fill {chest} grain-rye:32")
        wait(lambda: fed() and goods("bread-rye-charred"), 900, "somebody to take the burnt bread out", 1)
        print(f"PASS after {clock()} somebody took a burnt loaf out of the oven that was left in there", flush=True)
        wait(lambda: fed() and goods("bread-rye-perfect"), 1800, "new bread", 1)
        print(f"PASS after {clock()} and new bread comes out of it", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

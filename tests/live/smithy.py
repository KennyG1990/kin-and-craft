"""#639, #429: the smith of a community that nobody owns forges the tool that nobody has any more.

    python -B tests/live/smithy.py <engine folder> <saved world>

First the anvil of the game takes every blow that the mod has thought of, for each recipe that needs one ingot. Then a smith comes to live in a camp with copper and charcoal,
where the only felling axe is worn out. Nobody gives an order. The builder puts up a smithy, and the smith moves in and forges an axe. The server is killed while they hammer.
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

HOME, PORT = ROOT / "run/smithy", 48154
COPPER, COAL = 60, 32


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began = time.monotonic()
    clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731

    def enter():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
    try:
        enter()
        shapes = s.host("hammering")
        bad = {k: v for k, v in shapes.items() if not v.startswith("ok")}
        for tool in ("hammerhead-copper", "axehead-copper", "sawblade-copper", "pickaxehead-copper", "metalnailsandstrips-copper", "hoehead-copper"):
            assert tool in shapes and tool not in bad, (tool, shapes.get(tool))
        print(f"PASS the anvil of the game takes the blows for {len(shapes) - len(bad)} of {len(shapes)} shapes: {dict(sorted(shapes.items()))}", flush=True)
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        x, y, z, area = around(at)
        look = teller(s, at, began, "smith|forg|copper|anvil|crucible|hammer|charcoal|axe|head|is full|could not|cold")
        people = lambda: near(s, at, 120)  # noqa: E731

        def goods(*kinds):
            """In chests and in packs."""
            all_of = Counter()
            for there in [s.host(f"chests {area}"), *[p["Pack"] or {} for p in people()]]:
                all_of.update({k: n for k, n in there.items() if k.startswith(kinds)})
            return all_of

        def calm():
            s.host(f"calm {x},{z} 100")
            s.host("fed 100")
            return look()
        for c in s.host(f"find {area} chest-"):
            for kind in ("axe-", "charcoal", "nugget-", "metalbit-"):
                s.host(f"take {c} {kind}")
        tools = next(c for c in s.host(f"find {area} chest-") if any(k.startswith("saw-") for k in s.host(f"chest {c}")))
        chest = max(s.host(f"find {area} chest-"), key=lambda c: 16 - len(s.host(f"chest {c}")))
        s.host(f"fill {tools} axe-felling-copper:1:3")
        s.host(f"fill {chest} nugget-nativecopper:{COPPER} charcoal:{COAL} log-placed-birch-ud:48 firewood:8 stick:4")
        print(f"  {COPPER} nuggets and {COAL} charcoal lie at {chest}, and the only axe is worn out. A smith comes:", s.host(f"call smith {x},{z}"), flush=True)
        smiths = lambda: [p for p in people() if p["Now"]["trade"] == "Smith" and p["Home"]]  # noqa: E731
        wait(lambda: calm() and smiths(), 1200, "the smith to live there", 3)
        smith = smiths()[0]["Name"]
        print(f"PASS after {clock()} {smith}, a smith, lives there", flush=True)
        wait(lambda: calm() and "wants a smithy" in s.text(), 3600, "somebody to think of a smithy", 2)
        there = lambda kind: s.host(f"find {area} {kind}")  # noqa: E731
        wait(lambda: calm() and there("forge") and there("anvil-") and there("ingotmold-"), 5400, "the smithy to stand", 3)
        print(f"PASS after {clock()} the smithy stands, with the anvil at {there('anvil-')}", flush=True)
        blow = lambda: re.match(r"Forging a copper felling axe · blow (\d+)/(\d+)", calm().get(smith) or "")  # noqa: E731
        wait(lambda: (m := blow()) and int(m[1]) >= 10, 3600, "the smith to forge an axe", .5)
        had = goods("axe-", "saw-", "pickaxe-", "hammer-", "crucible-", "tongs")
        print(f"PASS after {clock()} {smith} forges an axe, because nobody has a good one. The server is killed after {blow() and blow()[0]}", flush=True)
        s.do("autosavenow", "")
        s.kill()
        enter()
        visit(s, at)
        settled(s, at)
        s.do("time calendarspeedmul 0.2", "0.2")
        wait(lambda: calm() and goods("axe-felling-copper")["axe-felling-copper"] >= 2, 2400, "the axe to be finished", 1)
        now = goods("axe-", "saw-", "pickaxe-", "hammer-", "crucible-", "tongs", "nugget-", "metalbit-", "charcoal")
        assert all(now[k] >= n for k, n in had.items()), (had, now)
        copper = now["nugget-nativecopper"] + now["metalbit-copper"]
        assert copper == COPPER - 20, f"{COPPER - copper} pieces of copper are gone for one axe"
        left = [n for c in there("chest-") for n in s.host(f"wear {c} axe-felling-copper")]
        print(f"PASS after {clock()} the axe is done, and took one ingot: {dict(now)}. The axes in the chests are good for {left} more trees", flush=True)
        wait(lambda: calm() and any("Felling" in (a or "") for a in look().values()), 2400, "the wood cutter to use it", 1)
        print(f"PASS after {clock()} the wood cutter fells a tree with it", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

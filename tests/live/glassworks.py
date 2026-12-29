"""#661: the glassmaker of a community that nobody owns, and the windows of its houses.

    python -B tests/live/glassworks.py <engine folder> <saved world with houses>

The windows of the houses are closed with the wall, because nobody had glass. A glassmaker comes to live there. Quartz and charcoal lie in a chest, and nobody gives an order. The builder puts
up a glassworks, and the glassmaker moves in and melts the quartz. They die while it burns, and another one comes, takes the furnace down (#673), and builds a new one for the rest (#675).
Somebody puts the glass into the windows, and the server is killed while they do that. Nothing may get lost.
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

HOME, PORT = ROOT / "run/glassworks", 48190
QUARTZ, COAL, KEEP = 48, 12, 4  # KEEP: so much glass is left in each chest after the first fire.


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
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z, area = around(at)
        look = teller(s, at, began, "lass|uartz|harcoal|loomery|urnace|rick|indow|ickaxe|firestarter|is full|could not")
        speed = [.5]

        def pace(to):
            if speed[0] != to:
                s.do(f"time calendarspeedmul {to}", str(to))
                speed[0] = to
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
            does = look()
            pace(3 if any((a or "").startswith("Smelting") for a in does.values()) else .5)  # A fire burns for ten hours.
            return does
        shut = lambda: s.host(f"windows {x},{z}")  # noqa: E731
        panes = lambda: s.host(f"cells {area} glass-plain")  # noqa: E731
        closed, before = shut(), panes()
        kinds = Counter(s.host(f"cells {c} {c}").get(c, "air") for c in closed)
        assert closed, "No window is closed there, so this shows nothing."
        print(f"  {len(closed)} windows are closed with {dict(kinds)}, and {len(before)} blocks of glass stand there", flush=True)
        for c in s.host(f"find {area} chest-"):
            for kind in ("ore-quartz", "charcoal", "glass-"):
                s.host(f"take {c} {kind}")
        chest = max(s.host(f"find {area} chest-"), key=lambda c: 16 - len(s.host(f"chest {c}")))
        s.host(f"fill {chest} ore-quartz:{QUARTZ} charcoal:{COAL} log-placed-birch-ud:32")
        print(f"  {QUARTZ} quartz and {COAL} charcoal lie at {chest}. A glassmaker comes:", s.host(f"call glass {x},{z}"), flush=True)
        makers = lambda: [p for p in people() if p["Now"]["trade"] == "Glassmaker" and p["Home"]]  # noqa: E731
        wait(lambda: calm() and makers(), 1200, "the glassmaker to live there", 3)
        maker = makers()[0]["Name"]
        print(f"PASS after {clock()} {maker}, a glassmaker, lives there", flush=True)
        wait(lambda: calm() and "wants a glassworks" in s.text(), 3600, "somebody to think of a glassworks", 2)
        there = lambda kind: s.host(f"find {area} {kind}")  # noqa: E731
        wait(lambda: calm() and there("bloomerybase-") and there("bloomerychimney"), 5400, "the glassworks to stand", 3)
        print(f"PASS after {clock()} the glassworks stands, with the furnace at {there('bloomerybase-')}", flush=True)
        wait(lambda: "Smelting" in (calm().get(maker) or ""), 3600, "the furnace to burn", 1)
        print(f"PASS after {clock()} the furnace burns: {look()[maker]}", flush=True)
        s.host(f"hurt {makers()[0]['Id']} 1000")
        wait(lambda: not makers(), 60, "the glassmaker to die", 1)
        print("  They die. Another one comes:", s.host(f"call glass {x},{z}"), flush=True)
        wait(lambda: calm() and makers(), 1200, "the next glassmaker to live there", 3)
        maker = makers()[0]["Name"]
        print(f"PASS after {clock()} {maker} is the glassmaker now", flush=True)
        pace(3)
        wait(lambda: look() and "takes down the old furnace" in s.text(), 3000, "them to take the furnace down when it is out", 1)
        pace(.5)
        print(f"PASS after {clock()} {maker} took the furnace down that somebody else had lit", flush=True)
        made = wait(lambda: calm() and goods("glass-plain")["glass-plain"], 3000, "the first glass", 1)
        left = goods("ore-quartz", "charcoal")
        assert QUARTZ - left["ore-quartz"] == 2 * made and COAL - left["charcoal"] == made // 2, (made, left)
        print(f"PASS after {clock()} {made} blocks of glass came out of one fire, for {2 * made} quartz and {made // 2} charcoal", flush=True)
        walls = goods(*kinds)
        gone = 0
        for c in s.host(f"find {area} chest-"):  # Somebody takes most of it, so one fire is not enough. (#675)
            there = s.host(f"chest {c}").get("glass-plain", 0)
            if there > KEEP:
                s.host(f"take {c} glass-plain")
                s.host(f"fill {c} glass-plain:{KEEP}")
                gone += there - KEEP
        assert 0 < made - gone < len(closed), (made, gone, len(closed))
        print(f"  {gone} of them are taken away, and {made - gone} are left for {len(closed)} windows", flush=True)
        wait(lambda: calm() and 0 < len(panes()) - len(before) < made - gone, 3000, "somebody to put glass into a window", .3)
        assert any("window" in (a or "") for a in look().values()), look()
        print(f"PASS after {clock()} {len(panes()) - len(before)} windows have glass, and nobody told them to. The server is killed", flush=True)
        s.do("autosavenow", "")
        s.kill()
        enter()
        visit(s, at)
        settled(s, at)
        s.do("time calendarspeedmul 0.5", "0.5")

        def done():
            calm()
            first, new, last = len(shut()), len(panes()) - len(before), len(shut())  # Somebody may put one in meanwhile.
            assert last <= len(closed) - new <= first, (first, new, last, len(closed))
            return new if new >= min(made - gone, len(closed)) or not shut() else None
        wait(done, 3600, "all of the first glass to be in windows", 2)
        print(f"PASS after {clock()} {len(panes()) - len(before)} of {len(closed)} windows have glass", flush=True)

        def finished():
            calm()
            hour = float(s.host("hour")) % 24
            if hour > 20 or hour < 6:
                s.do("time set 7", "time set")
            return not shut() or QUARTZ - goods("ore-quartz")["ore-quartz"] >= 2 * (len(closed) + 4) and time.monotonic() - ended() > 600
        last = [time.monotonic(), len(shut())]

        def ended():
            if len(shut()) != last[1]:
                last[:] = [time.monotonic(), len(shut())]
            return last[0]
        wait(finished, 7200, "the other windows", 3)
        new, stock = len(panes()) - len(before), goods("glass-plain")["glass-plain"]
        rest = goods("ore-quartz", "charcoal", "bloomery", "burnedbrick", "pickaxe-", "firestarter")
        assert 2 * (new + stock + gone) == QUARTZ - rest["ore-quartz"] and new > made - gone, (new, stock, gone, dict(rest))
        print(f"PASS after {clock()} {maker} built a new furnace, and it gave {new + stock + gone - made} more", flush=True)
        print(f"PASS after {clock()} {new} of {len(closed)} windows have glass and {stock} blocks are left. Still closed: {shut()}. In the chests: {dict(rest)}. "
              f"What was in the openings: {dict(kinds)} there, {dict(walls)} in the chests before and {dict(goods(*kinds))} now", flush=True)
        assert "puts glass into the window" in s.text() and len(goods("burnedbrick")) == 1, dict(goods("burnedbrick"))
        assert len(shut()) <= len(closed) // 5, "More than a fifth of the windows are still closed."
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

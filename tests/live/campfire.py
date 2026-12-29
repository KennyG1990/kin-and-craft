"""Live trial: people of a camp light their fire in the evening, before they sit down there (#506).

    python -B tests/live/campfire.py <folder with SocietySim.Cli.dll> <saved world>

The saved world is that of a camp with a house. On the first evening there is no wood in any chest. They sit at the cold fire and
nobody waits. Then there is some firewood, and one of them lights the fire. It burns while the server starts again, and goes out by
itself. On the second evening there are only logs. Somebody splits as many as the fire takes. Nobody is told anything.
"""
import math
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/campfire", 48006


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)

    def begin():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        s.do("time calendarspeedmul 0.5", "0.5")  # An hour takes two minutes.
        return at
    try:
        at = begin()
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        low, high = f"{x - 48},{y - 24},{z - 48}", f"{x + 48},{y + 24},{z + 48}"
        chests = s.host(f"find {low} {high} chest-")
        steps, told = [], {}

        def take(*kinds):
            for c in chests:
                for kind in kinds:
                    s.host(f"take {c} {kind}")

        def look():
            for p in near(s, at, 120):
                now = p["Now"]["activity"] or ""
                if told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    if re.search("fire|Eating", now):
                        steps.append((p["Name"], now))
                        print(f"  {time.monotonic() - began:5.0f} s, {s.host('hour') % 24:.1f} h  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            s.healthy("There are no ")  # Such as logs. The trial has taken them away, and two may want the last ones.
            return told

        def burns():
            return [c for c, what in s.host(f"cells {low} {high} firepit-").items() if "lit" in what]

        def wood(kind="firewood"):
            """In chests, in pockets and in the fires."""
            goods = [s.host(f"chests {low} {high}"), *[p["Pack"] or {} for p in near(s, at, 120)]]
            return sum(n for g in goods for k, n in g.items() if k.startswith(kind))

        def feed():
            finds = max(chests, key=lambda c: sum(n for k, n in s.host(f"chest {c}").items() if k.startswith(("stone-", "flint"))))
            for kind in ("soil-", "packeddirt", "fruit-", "stick", "clay-"):  # By the next day it is full.
                s.host(f"take {finds} {kind}")
            s.host(f"fill {finds} bread-spelt-perfect:16")
            return finds
        began = time.monotonic()
        # Their chest for what they find, which has all the stones in it.
        finds = feed()
        middle = min(s.host(f"find {low} {high} firepit-"), key=lambda c: math.dist(tuple(map(int, c.split(","))), (x, y, z)))
        s.do("time set 17", "time set")
        s.host("fed 60")
        ate = set()

        def eats(count):
            take("log-", "firewood")
            assert not burns(), "A fire burns without wood."
            ate.update(n for n, a in look().items() if a.startswith("Eating"))
            return len(ate) >= count
        wait(lambda: eats(3), 420, "three of them to eat at the cold fire", .5)
        assert not any("Lighting the fire" in a for _, a in steps), steps
        print(f"PASS without wood {sorted(ate)} eat at a cold fire, and nobody waits for it", flush=True)

        # Now there is some. It is not eight yet.
        assert s.host("hour") % 24 < 19.5, s.host("hour") % 24
        s.host(f"fill {finds} firewood:9 firestarter:1")
        before = wood()

        def lit():
            take("log-")
            look()
            return burns()
        fires = wait(lit, 240, "somebody to light the fire", .5)
        began_fire = time.monotonic()
        assert fires == [middle], (fires, middle)
        wait(lambda: look() and not any("firewood" in (p["Pack"] or {}) for p in near(s, at, 120)), 90, "the rest to be back in the chest", .5)
        kept = lambda: s.host(f"chest {finds}").get("firewood", 0)  # noqa: E731
        left = kept()
        assert before - left == 6 and wood() >= before - 2, f"They took {before - left} pieces of firewood, and {wood()} are left of {before}."  # One burns already.
        assert wood("firestarter") >= 1, "The firestarter is gone."
        print(f"PASS at {s.host('hour') % 24:.1f} o'clock the fire in the middle burns. It took {before - left} of {before} pieces of firewood, and the firestarter is back", flush=True)
        s.stop()
        assert begin() == at
        steps.clear()
        end = time.monotonic() + 40
        while time.monotonic() < end:
            assert burns() == [middle], "After a restart it is out."
            look()
            time.sleep(1)
        assert not any("Lighting the fire" in a for _, a in steps) and kept() == left, (steps, kept(), left)
        print("PASS it burns after a restart of the server, and nobody lights it again", flush=True)

        def out():
            look()
            return not burns()
        wait(out, 900, "the fire to go out", 1)
        clock = s.host("hour") % 24
        assert clock >= 21 or clock < 7, clock
        assert wood() == left, (wood(), left)
        print(f"PASS it goes out by itself after about {(time.monotonic() - began_fire) / 60:.0f} minutes, at {clock:.1f} o'clock", flush=True)

        # Only logs, and nothing that they build.
        s.do("time set 16", "time set")
        feed()
        take("firewood", "firestarter")
        s.host(f"fill {finds} log-placed-oak-ud:26 stick:16 drygrass:8")
        # The rest of it is full of stones, as it often is. The firewood has to go somewhere else.
        while True:
            try:
                s.host(f"fill {finds} stone-granite:64")
            except Exception:  # Not one more fits.
                break
        steps.clear()
        ate.clear()

        def warm():
            ate.update(n for n, a in look().items() if a.startswith("Eating") and burns())
            return len(ate) >= 2
        wait(warm, 720, "two of them to eat at a fire that burns", .5)
        assert any("Making firewood" in a for _, a in steps) and any("Lighting the fire" in a for _, a in steps), steps
        oak = wood("log-placed-oak")
        assert oak >= 24, f"They split {26 - oak} logs."
        print(f"PASS on the next evening somebody splits {26 - oak} logs for it, and {sorted(ate)} eat at a warm fire", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())

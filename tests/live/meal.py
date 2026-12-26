"""Live trial: people of a camp pick berries and mushrooms, and eat together in the evening (#386, #472).

    python -B tests/live/meal.py <folder with SocietySim.Cli.dll> <saved world> [talk]
    python -B tests/live/meal.py <folder with SocietySim.Cli.dll> first

The saved world is that of a camp with a house. All food is taken out of its chests. Then ripe and unripe bushes stand at its edge, a
good mushroom and a poisonous one. The server ends in the middle of the meal, and nothing gets lost. On the next day there is nothing to
eat, and nobody waits for it.

With "talk" a couple of the camp wants a child on one of the evenings (#492). They eat first and talk about it afterwards.
With "first" a new camp eats the bread that it began with on its first evening (#495).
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

HOME, PORT = ROOT / "run/meal", 47970
FOOD = re.compile(r"(?:game:)?(fruit-|mushroom-|bread-)")


def world(engine, saved, home, port):
    s = Wild(engine, home, port)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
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
        return at
    return s, begin


def talk(engine, saved):
    s, begin = world(engine, saved, HOME.with_name("meal-talk"), PORT + 12)
    try:
        at = begin()
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        chest = max(s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-"), key=lambda c: s.host(f"chest {c}").get("bread-spelt-perfect", 0))
        for evening in range(1, 9):
            s.do("time add 1 days", "")
            s.do("time set 16", "time set")
            s.do("time calendarspeedmul 1", "1")  # An hour is a minute.
            s.host(f"take {chest} bread-")
            s.host(f"fill {chest} bread-spelt-perfect:30")
            s.host("fed 45")
            people = {p["Name"] for p in near(s, at)}
            before = {n: v["Ate"] for n, v in s.host("fed").items() if n in people}
            talked, last, dug = {}, {}, {}

            def over():
                fed = s.host("fed")
                for p in near(s, at):
                    n, a = p["Name"], p["Now"]["activity"] or ""
                    if a != last.get(n) and re.search("eat|Eat|Talking|Listening|evening with", a):
                        print(f"  {float(s.host('hour')) % 24:5.2f} h  {n}: {a}", flush=True)
                    last[n] = a
                    if a == "Digging in the mine" and (hour := float(s.host("hour")) % 24) > 17:
                        dug[n] = round(hour, 1)  # The last time that they were seen there.
                    if n in before and re.search("about a child|Listening to|evening with", a) and n not in talked:
                        talked[n] = fed[n]["Ate"] > before[n]
                s.healthy()
                return float(s.host("hour")) % 24 >= 21
            wait(over, 420, "the end of the evening", 1)
            fed = s.host("fed")
            if dug:
                print(f"  In the mine until: {dug}", flush=True)
            assert all(talked.values()), f"They talked before they had eaten: {talked}"
            assert all(fed[n]["Ate"] > before[n] for n in before if n in fed), f"Somebody ate nothing: {before}, {fed}"
            if len(talked) >= 2:
                break
            print(f"  Evening {evening}: all of them ate, and nobody wanted to talk about a child.", flush=True)
        assert len(talked) >= 2, "Nobody ever talked about a child."
        print(f"PASS on evening {evening} {' and '.join(talked)} ate first and then talked about a child", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


def first(engine):
    s = Wild(engine, HOME.with_name("meal-first"), PORT + 14)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        s.do("time set 9", "time set")
        at, _ = wait(lambda: camps(s), 1500, "a place", 3)[0]  # Up to 60 places are looked at, and some worlds have few.
        visit(s, at)
        settled(s, at)
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        people = {p["Name"] for p in near(s, at)}
        loaves = {c: n for c in s.host(f"find {area} chest-") if (n := s.host(f"chest {c}").get("bread-spelt-perfect", 0))}
        assert list(loaves.values()) == [2 * len(people)], (loaves, people)
        tools = [c for c in s.host(f"find {area} chest-") if any(k.startswith("axe-") for k in s.host(f"chest {c}"))]
        assert not set(tools) & set(loaves), "The bread lies between the tools."
        print(f"PASS {len(people)} people begin with {sum(loaves.values())} loaves in a chest of their own", flush=True)
        s.host("fed 45")
        s.do("time set 16", "time set")
        s.do("time calendarspeedmul 1", "1")  # An hour is a minute.
        ate = set()

        def eats():
            s.healthy()
            ate.update(p["Name"] for p in near(s, at) if "Eating spelt bread" in (p["Now"]["activity"] or "") or "Eating bread" in (p["Now"]["activity"] or ""))
            return ate >= people or float(s.host("hour")) % 24 >= 21
        wait(eats, 420, "the end of the evening", .5)
        wait(lambda: all(v["Ate"] > 0 for n, v in s.host("fed").items() if n in people), 60, "the last of them to finish", 1)
        left = sum(s.host(f"chest {c}").get("bread-spelt-perfect", 0) for c in s.host(f"find {area} chest-"))
        fed = {n: round(v["Fed"]) for n, v in s.host("fed").items() if n in people}
        assert all(v["Ate"] > 0 for n, v in s.host("fed").items() if n in people) and left < 2 * len(people), (ate, fed, left)
        print(f"PASS on the first evening all of them ate, and {left} loaves are left. How they are fed now: {fed}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


def main(engine, saved):
    s, begin = world(engine, saved, HOME, PORT)
    try:
        began = time.monotonic()
        at = begin()
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        chests = s.host(f"find {area} chest-")
        for c in chests:
            for kind in ("fruit-", "mushroom-", "bread-"):
                s.host(f"take {c} {kind}")
        s.host(f"ripen {area} no")
        # What lies about can wait. The free ground nearest to a place fifteen blocks away.
        ground = {}
        for k, v in s.host(f"cells {x + 8},{y - 6},{z - 12} {x + 20},{y + 6},{z + 12}").items():
            cx, cy, cz = map(int, k.split(","))
            if not v.startswith(("tallgrass", "flower", "loose")):
                if cy > ground.get((cx, cz), (-999, ""))[0]:
                    ground[cx, cz] = (cy, v)
        soil = [(c, h) for c, (h, v) in ground.items() if v.startswith("soil-")]
        spots = [(cx, h + 1, cz) for (cx, cz), h in sorted(soil, key=lambda s: (abs(s[1] - y), s[0]))]
        assert len(spots) >= 12, (len(spots), list(ground.items())[:9])
        spots = spots[::max(1, len(spots) // 12)][:12]
        plants = {}
        for n, (cx, cy, cz) in enumerate(spots):
            code = "mushroom-fieldmushroom-normal" if n == 9 else "mushroom-deathcap-normal" if n == 10 else "mushroom-fieldmushroom-normal" if n == 11 else "fruitingbush-wild-blueberry-free"
            s.host(f"set game:{code} {cx},{cy},{cz} {cx},{cy},{cz}")
            plants[f"{cx},{cy},{cz}"] = code
        bushes = [k for k, v in plants.items() if v.startswith("fruiting")]
        ripe, unripe = bushes[:6], bushes[6:]
        for k in ripe:
            s.host(f"ripen {k} {k} yes")
        for k in unripe:
            s.host(f"ripen {k} {k} no")
        there = lambda: {k: s.host(f"cells {k} {k}").get(k) for k in plants}  # noqa: E731
        spot9 = next(k for k, v in plants.items() if "fieldmushroom" in v)
        assert there() == plants, there()

        def food():
            """What there is, in chests and on people."""
            all_of = {}
            for goods in [s.host(f"chests {area}")] + [p["Pack"] or {} for p in near(s, at)]:
                for code, count in goods.items():
                    if FOOD.match(code):
                        all_of[code] = all_of.get(code, 0) + count
            return all_of

        def counted():
            """The same twice in a row. What goes from a chest into a pack in between would count double."""
            now = food()
            while now != (now := food()):
                pass
            return now
        assert not food(), food()
        s.host("fed 60")
        did, most = {}, 0

        def picked():
            nonlocal most
            now = {p["Name"]: p["Now"]["activity"] or "" for p in near(s, at)}
            pickers = [n for n, a in now.items() if a.startswith("Picking")]
            most = max(most, len(pickers))
            for n in pickers:
                did[n] = did.get(n, 0) + 1
            s.healthy()
            return not set(ripe) & set(s.host(f"ripen {area}")) and there()[spot9] in (None, "air")
        wait(picked, 1500, "the ripe bushes to be picked", 3)
        now = there()
        assert all(now[k] == plants[k] for k in bushes), "A bush is gone."
        left = {k: int(h) for k, h in (line.split() for line in s.host(f"ripen {area} hours")) if k in bushes}
        assert all(left[k] > 1500 for k in unripe) and all(left[k] < 1500 for k in ripe), ("Somebody picked what was not ripe.", left)
        assert now[next(k for k, v in plants.items() if "deathcap" in v)], "Somebody took the poisonous mushroom."
        for _ in range(40):  # It goes into the chest. Danger has trials of its own.
            s.host(f"calm {x},{z} 100")
            time.sleep(1)
        got = food()
        assert sum(n for c, n in got.items() if "fruit" in c) >= 12 and not any("deathcap" in c for c in got), got
        assert most <= 2, most
        print(f"PASS after {(time.monotonic() - began) / 60:.0f} minutes they have {got}. The {len(bushes)} bushes still stand, and so does the poisonous mushroom. Who went: {sorted(did)}", flush=True)

        # The evening.
        people = [n for n in s.host("fed") if n in {p["Name"] for p in near(s, at)}]
        s.host("fed 45")
        s.do("time set 17", "time set")
        before, together, last, broken, seats = food(), 0, {}, False, {}

        def ate():
            nonlocal together, broken
            here = near(s, at)
            for p in here:
                a = p["Now"]["activity"] or ""
                if last.get(p["Name"]) != a and re.search("eat|Eat|Sitting", a):
                    print(f"  {float(s.host('hour')) % 24:5.2f} h  {p['Name']}: {a} {p['Pack'] or ''}", flush=True)
                last[p["Name"]] = a
                if a.startswith("Eating"):
                    seats[p["Name"]] = round(math.hypot(p["X"] - x - .5, p["Z"] - z - .5), 1)
            together = max(together, sum((p["Now"]["activity"] or "").startswith(("Eating", "Sitting with the others")) for p in here))
            s.healthy()
            # In the middle of it.
            if not broken and together >= 1 and any(FOOD.match(c) for p in here for c in (p["Pack"] or {})):
                broken = True
                had, fed = counted(), s.host("fed")
                s.stop()
                begin()
                s.do("time calendarspeedmul 0.5", "0.5")
                now, then = counted(), s.host("fed")
                eaten = sum(round((then[n]["Fed"] - fed[n]["Fed"]) * 2.4 / 80) for n in people if n in then and then[n]["Fed"] > fed[n]["Fed"] + 5)
                assert sum(now.values()) + eaten >= sum(had.values()) - 1, (had, now, eaten)
                print(f"PASS the server ended in the middle of the meal, and no food is gone: {had} before, {now} after, {eaten} eaten meanwhile", flush=True)
                return False
            return all(s.host("fed")[n]["Ate"] > 0 for n in people) and not any((p["Now"]["activity"] or "").startswith(("Eating", "Sitting with")) for p in here)
        wait(ate, 900, "everybody to eat", 1)
        after = food()
        fed = s.host("fed")
        print(f"PASS {len(people)} people ate, {together} of them at the same time. {sum(before.values())} pieces of food before, {sum(after.values())} after. {({n: fed[n] for n in people})}", flush=True)
        assert sum(far < 5.5 for far in seats.values()) >= len(seats) - 1, f"They do not sit at the fire: {seats}"
        print(f"PASS they sat around the fire, so many blocks from it: {seats}", flush=True)
        assert together >= min(3, len(people) - 1), f"Only {together} of {len(people)} sat together."
        assert len(people) <= sum(before.values()) - sum(after.values()) <= 5 * len(people), (before, after)
        assert all(fed[n]["Fed"] > 50 for n in people), fed

        # Nothing left, and nothing ripe.
        for c in chests:
            for kind in ("fruit-", "mushroom-", "bread-", "redmeat-", "poultry-", "bushmeat-", "vegetable-"):  # They hunt, too.
                s.host(f"take {c} {kind}")
        s.host(f"ripen {area} no")
        s.host(f"set air {next(k for k, v in plants.items() if 'deathcap' in v)} {next(k for k, v in plants.items() if 'deathcap' in v)}")
        s.do("time add 1 days", "")
        s.do("time set 17", "time set")
        s.host("fed 20")
        end, waits, busy = time.monotonic() + 200, 0, set()
        while time.monotonic() < end:
            for p in near(s, at):
                a = p["Now"]["activity"] or ""
                waits += bool(re.search("Getting something to eat|Going to eat", a))
                if p["Now"]["job"] not in ("", "done", None):
                    busy.add(p["Name"])
            time.sleep(3)
        said = {n: v["Says"] for n, v in s.host("fed").items() if n in people}
        assert not waits, f"{waits} times somebody went to an empty chest."
        assert all(v in ("nothing", "yes") for v in said.values()) and "nothing" in said.values(), said
        print(f"PASS with nothing to eat nobody waits for it, and they say so: {said}. At work meanwhile: {sorted(busy)}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if sys.argv[2:] == ["first"]:
        first(Path(sys.argv[1]).resolve())
    else:
        (talk if sys.argv[3:] == ["talk"] else main)(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())

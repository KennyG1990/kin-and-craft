"""Live trial: the cook of a camp makes a stew, and all of them eat it out of bowls (#483, #484), or the potter makes the pot for it (#482).

    python -B tests/live/stew.py <folder with SocietySim.Cli.dll> <saved world>
    python -B tests/live/stew.py <folder with SocietySim.Cli.dll> pot <saved world with a kiln>

The first saved world is that of a camp with a house and a cook. All food is taken out of its chests. Raw meat and mushrooms lie with
what they found, and a pot and bowls in a chest of a house. Nobody gets an order. The server ends while the pot hangs over the fire.
In the evening they eat, and afterwards the bowls lie in a chest again, also when a wolf breaks the meal off. Then the bowls lie far from the pot, and somebody brings
them together. They eat from it until it is empty, and the next meat goes into it again. With "pot" there is a potter with a kiln and clay, and nobody
has a pot or a bowl.
"""
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/stew", 47976
FOOD = ("fruit-", "mushroom-", "bread-", "redmeat", "bushmeat", "poultry", "claypot-", "bowl-")


def world(engine, saved, name, port):
    s = Wild(engine, HOME.with_name(name), port)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    return s


def begin(s, trade):
    """The camp where somebody has this trade."""
    s.start()
    s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
    s.host(f"mode {FOUNDER} Spectator")
    s.host("peace")
    s.host("rain 0")
    for at, _ in sorted(camps(s), key=lambda c: -int((re.search(r"(\d+) people", c[1]) or "00")[1])):
        visit(s, at)
        settled(s, at)
        if any(p["Now"]["trade"] == trade for p in near(s, at)):
            return at
    raise AssertionError(f"No camp has a {trade}.")


def around(at):
    x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
    return x, y, z, f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"


def teller(s, at, began, words):
    told = {}

    def look():
        now = {p["Name"]: (p["Now"]["activity"] or "", p["Pack"] or {}) for p in near(s, at, 120)}
        for n, (a, pack) in now.items():
            if told.get(n) != a and re.search(words, a):
                print(f"  {time.monotonic() - began:5.0f} s  {float(s.host('hour')) % 24:4.1f} h  {n}: {a} {pack or ''}", flush=True)
            told[n] = a
        s.healthy()
        return {n: a for n, (a, _) in now.items()}
    return look


def main(engine, saved):
    s = world(engine, saved, "stew", PORT)
    began = time.monotonic()
    try:
        at = begin(s, "Cook")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z, area = around(at)
        look = teller(s, at, began, "stew|Roast|cook|meat|pot|bowl|fire|eat|Eat|Sitting|is full|could not")
        chests = s.host(f"find {area} chest-")
        for c in chests:
            for kind in FOOD:
                s.host(f"take {c} {kind}")
        s.host(f"ripen {area} no")
        lies = {c: s.host(f"chest {c}") for c in chests}
        finds = max(lies, key=lambda c: sum(n for k, n in lies[c].items() if k.startswith(("stone-", "flint"))))
        for kind in ("drygrass", "soil-", "packeddirt"):
            s.host(f"take {finds} {kind}")
        house = min((c for c in chests if c != finds), key=lambda c: sum(lies[c].values()))
        print("What they found lies at", finds, "and the pot at", house, lies[house], flush=True)
        people = {p["Name"]: p["Now"]["trade"] for p in near(s, at)}
        cook = next(n for n, t in people.items() if t == "Cook")
        s.host(f"fill {finds} redmeat-raw:12 mushroom-fieldmushroom-normal:6")
        s.host(f"fill {house} claypot-blue-fired:1 bowl-blue-fired:4 bowl-blue-fired:{len(people) - 4 or 1}")
        s.host("fed 60")
        fire = lambda: {c: s.host(f"chest {c}") for c in s.host(f"find {area} firepit-")}  # noqa: E731

        def everything():
            """Each thing that belongs to a meal, in chests, over fires and in packs. Chests: a fire counts there, too."""
            all_of = {}
            for goods in [s.host(f"chests {area}"), *[p["Pack"] or {} for p in near(s, at, 120)]]:
                for code, count in goods.items():
                    if code.startswith(FOOD):
                        all_of[code] = all_of.get(code, 0) + count
            return all_of
        wait(lambda: look() and any("claypot-blue-fired" in goods and "firewood" in goods for goods in fire().values()), 1500, "a pot over the fire", 1)
        chef = [n for n, a in look().items() if re.match("Cooking a stew|Lighting the fire", a)]
        before = everything()
        print(f"PASS after {time.monotonic() - began:.0f} s a pot is over the fire. At it: {chef}. All of it: {before}", flush=True)
        assert chef == [cook], f"{cook} is the cook."
        s.stop()
        begin(s, "Cook")
        s.do("time calendarspeedmul 0.5", "0.5")
        after = everything()
        count = lambda goods, start, end="": sum(n for k, n in goods.items() if k.startswith(start) and k.endswith(end))  # noqa: E731
        if after != before:  # It is done already.
            used = before["redmeat-raw"] - after.get("redmeat-raw", 0)
            assert after.get("claypot-blue-cooked") == 1 and used % 2 == 0 and 2 <= used <= 12, (before, after)
        assert count(after, "claypot-") == 1 and count(after, "bowl-") == count(before, "bowl-"), (before, after)
        print(f"PASS the server ended while it cooked, and nothing is gone: {after}", flush=True)
        wait(lambda: look() and "claypot-blue-cooked" in s.host(f"chests {area}"), 900, "the stew to be in a chest", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s the stew stands in a chest: { {k: v for k, v in s.host(f'chests {area}').items() if k.startswith(FOOD)} }", flush=True)

        def evening(level):
            """All of them eat. What each of them had, and how they are fed afterwards."""
            s.host("fed 100")  # Whoever has begun to eat something ends that first.
            wait(lambda: not any(re.match("Getting something to eat|Going to eat|Eating|Sitting with|Putting my bowl", a) for a in look().values()), 300, "nobody to be at a meal", 1)
            s.host(f"fed {level}")
            s.do("time set 17", "time set")
            last, ate = {n: v["Ate"] for n, v in s.host("fed").items()}, {}

            def eaten():
                for n, a in look().items():
                    if a.startswith("Eating"):
                        ate.setdefault(n, a)
                # On the evening on which the pot runs out there is not enough for all of them, and this trial took everything else away.
                return all(v["Ate"] > last[n] or v["Says"] == "nothing" for n, v in s.host("fed").items() if n in people)
            wait(eaten, 900, "everybody to eat", 1)
            fed = {n: v["Fed"] for n, v in s.host("fed").items() if n in people}
            wait(lambda: look() is not None and not any(k.startswith("bowl-") for p in near(s, at, 120) for k in (p["Pack"] or {})), 400, "the bowls to be back", 1)
            there = {k: v for k, v in s.host(f"chests {area}").items() if k.startswith(("bowl-", "claypot-"))}
            assert there.get("bowl-blue-fired") == before.get("bowl-blue-fired") and count(there, "claypot-") == 1 and len(there) == 2, (there, before)
            return ate, fed, there
        ate, fed, there = evening(45)
        assert sum(a == "Eating stew" for a in ate.values()) >= len(people) - 1 and min(fed.values()) > 90, (ate, fed)
        print(f"PASS all of them ate: {ate}. How they are fed now: {fed}. Pot and bowls are back in the chests: {there}", flush=True)

        # A wolf comes in the middle of the meal.
        s.do("time add 1 days", "")
        s.host("fed 45")
        s.do("time set 17", "time set")
        wait(lambda: sum(a.startswith("Eating") for a in look().values()) >= 2, 600, "two of them to eat", .3)
        hearth = max(fire(), key=lambda f: -sum(abs(int(q) - m) for q, m in zip(f.split(","), (x, y, z))))
        fx, fy, fz = map(int, hearth.split(","))
        foe = s.host(f"spawn game:wolf-eurasian-adult-male {fx + 7},{fy + 1},{fz + 7}")
        wait(lambda: any(re.match("Running from|Shouting|Hiding|Looking out", a) for a in look().values()), 60, "them to run from the wolf", .3)
        time.sleep(8)
        s.host(f"gone {foe}")
        wait(lambda: look() is not None and not any(k.startswith("bowl-") for p in near(s, at, 120) for k in (p["Pack"] or {})), 600, "the bowls to be back", 1)
        there = {k: v for k, v in everything().items() if k.startswith(("bowl-", "claypot-"))}
        assert there.get("bowl-blue-fired") == before.get("bowl-blue-fired") and count(there, "claypot-") == 1, (there, before)
        print(f"PASS a wolf broke off the meal, and pot and bowls are back: {there}", flush=True)

        # The bowls lie elsewhere. Nobody could eat from the pot then.
        stands = next(c for c in chests if "claypot-blue-cooked" in s.host(f"chest {c}"))
        far = next(c for c in chests if c not in (stands, finds) and len(s.host(f"chest {c}")) < 8)
        for c in chests:
            s.host(f"take {c} bowl-")
        s.host(f"fill {far} bowl-blue-fired:{len(people)}")
        s.do("time add 1 days", "")
        s.do("time set 9", "time set")
        wait(lambda: look() is not None and any("claypot-blue-cooked" in goods and "bowl-blue-fired" in goods for goods in (s.host(f"chest {c}") for c in chests)), 600, "the bowls to be beside the pot", 1)
        print(f"PASS the bowls lay in the chest at {far}, and somebody brought them and the pot together", flush=True)

        def with_room():
            """The first chest that is not full. With so many places to leave free "stuff" only counts them."""
            return next(c for c in (finds, *lies) if s.host(f"stuff {c} 99 stick:1"))

        # Until it is empty.
        couple = None
        for n in range(2, 9):
            ate, fed, there = evening(5)
            print(f"  Evening {n}: {ate}, fed {fed}, {there}", flush=True)
            while couple is None and s.host("hour") % 24 < 19.5:  # Two of them talk about a child when they have eaten.
                home = {n: a for n, a in look().items() if a.startswith("Spending the evening with")}
                if len(home) == 2:
                    couple = home
                time.sleep(1)
            if couple and couple != "ate":
                roomy = with_room()
                s.host(f"fill {roomy} bread-spelt-perfect:8")
                s.host("fed 20")
                hungry = {n: v["Ate"] for n, v in s.host("fed").items() if n in couple}
                wait(lambda: look() and all(v["Ate"] > hungry[n] for n, v in s.host("fed").items() if n in hungry), 300, f"a hungry couple to eat: {couple}", 1)
                print(f"PASS two who spend the evening together go to eat when they are hungry again: {couple}", flush=True)
                couple = "ate"
                s.host(f"take {roomy} bread-")
                there = {k: v for k, v in s.host(f"chests {area}").items() if k.startswith(("bowl-", "claypot-"))}
            if "claypot-blue-fired" in there and couple == "ate":
                break
            s.do("time add 1 days", "")
        assert "claypot-blue-fired" in there, there
        print(f"PASS after {n} evenings the pot is empty", flush=True)
        assert couple == "ate", "No couple spent an evening together."
        s.do("time add 1 days", "")
        s.do("time set 9", "time set")
        s.host(f"take {finds} redmeat")
        s.host(f"fill {with_room()} redmeat-raw:6")
        wait(lambda: any(a.startswith("Cooking a stew") for a in look().values()), 900, "the next stew", 1)
        print("PASS the next meat goes into the same pot", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


def pot(engine, saved):
    s = world(engine, saved, "stew-pot", PORT + 2)
    began = time.monotonic()
    try:
        at = begin(s, "Potter")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z, area = around(at)
        look = teller(s, at, began, "pot|bowl|clay|kiln|Firing|is full|could not")
        for c in s.host(f"find {area} chest-"):
            for kind in ("claypot-", "bowl-"):
                s.host(f"take {c} {kind}")
        clay = lambda: s.host(f"chests {area}").get("clay-blue", 0) + sum((p["Pack"] or {}).get("clay-blue", 0) for p in near(s, at, 120))  # noqa: E731
        print("Clay in their chests:", clay(), flush=True)
        fast = False

        def burnt(what, count):
            nonlocal fast
            s.host(f"calm {x},{z} 100")
            now = look()
            burns = any(a.startswith("Firing") for a in now.values())
            if burns != fast:
                fast = burns
                s.do(f"time calendarspeedmul {2 if fast else 0.5}", "")
            return s.host(f"chests {area}").get(what, 0) >= count
        wait(lambda: burnt("claypot-blue-fired", 1), 3000, "a cooking pot", 2)
        goods = s.host(f"chests {area}")
        assert sum(n for k, n in goods.items() if k.startswith("bowl-")) <= 1, ("More bowls came first.", goods)  # One was in the kiln already.
        print(f"PASS after {(time.monotonic() - began) / 60:.0f} minutes the potter has made a cooking pot. Clay left: {clay()}", flush=True)
        had = goods.get("bowl-blue-fired", 0)
        wait(lambda: burnt("bowl-blue-fired", had + 1), 3000, "a bowl", 2)
        goods = s.host(f"chests {area}")
        assert goods.get("claypot-blue-fired") == 1, goods
        print(f"PASS after {(time.monotonic() - began) / 60:.0f} minutes there is a bowl, too, and no second pot. Clay left: {clay()}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) == 3:
        main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
    elif len(sys.argv) == 4 and sys.argv[2] == "pot":
        pot(Path(sys.argv[1]).resolve(), Path(sys.argv[3]).resolve())
    else:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll and a saved world, with \"pot\" before it for the potter.")

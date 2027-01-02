"""#529: a community grows past twelve people, as long as it has food for them.

    python -B tests/live/bigger.py <engine folder> <saved world> [<people>]

The timber and the grass for the houses lie there, and food for some days. Somebody comes for every free bed. When eleven live there somebody takes all of their food away. From then on they begin no
house, and they say why. Then the food is back, and they build on until as many live there as asked for, 14 without a number. Everybody has a bed of their own then, and work.
Trades may move into closed workshops meanwhile (#875), and every few minutes it says how much cob there is, in chests and in hands (#880).
Their land grows with them (#873): no plot is lost, it stays in one piece, and in the end there are as many as so many people get.
"""
from collections import Counter
from pathlib import Path
import json
import re
import sys
import time

from camps import near
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
import timetable
from walls import trunk_of
from works import Site

HOME, PORT = ROOT / "run/bigger", 48094
ORDER = "builder arborist cook guard breeder farmer potter builder guard smith baker glass builder guard arborist cook breeder farmer potter".split()


def main(engine, saved, people=14):
    c = Site(engine, saved, HOME, PORT, True)
    (c.s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "MostVillagers": 40, "Children": false}', "utf-8")
    s = c.s
    try:
        c.begin()
        # #546. Whoever comes from now on gets this day.
        first = {p["Id"] for p in near(s, c.at) if p["Village"]}
        s.host(f"manages {FOUNDER} {next(iter(first))}")
        timetable.page(s, None)  # The window asks which village this is before anybody presses something.
        said = timetable.page(s, "newday", timetable.DAYS["day"])
        assert said["Days"]["New"] == timetable.DAYS["day"], (said["Problem"], said["Days"])
        chests = lambda: s.host(f"find {c.x - 48},{c.y - 24},{c.z - 48} {c.x + 48},{c.y + 24},{c.z + 48} chest-")
        told, called, stocked, work = 0, 0, 0, Counter()
        s.host("closed on")
        counted, places = 0, {}
        some = next(iter(first))

        def land():
            kept = s.host(f"estate {FOUNDER} {some} {json.dumps({})}")["Reply"]
            return set(zip(kept["Plots"][::2], kept["Plots"][1::2])), kept["Due"], [(p["Plan"], p["State"], {(x >> 4, z >> 4) for x, z in zip(p["Rows"][::3], p["Rows"][1::3])}) for p in kept["Places"]]
        had = land()[0]
        owned = set(had)
        print(f"  They have {len(had)} plots of land", flush=True)
        bread, larder = "bread-spelt-perfect", trunk_of(Path(saved), (c.x, c.y, c.z), "Heap")

        def food(much=True):
            """They always have some of it, or none at all."""
            nonlocal stocked
            if time.time() - stocked < 45:
                return
            stocked = time.time()
            if not much:
                for x in chests():
                    for what in {re.match("[a-z]+-", k)[0] for k in s.host(f"chest {x}") if k.startswith(("bread-", "fruit-", "vegetable-", "redmeat-", "bushmeat-", "poultry-", "grain-", "mushroom-", "bowl-", "fish-"))}:
                        s.host(f"take {x} {what}")
            elif sum(s.host(f"chest {x}").get(bread, 0) for x in chests()) < 48:
                if s.host(f"stuff {larder} 99 {bread}:32") < 4:  # Nothing goes in yet. It says how many places are free.
                    for what in ("drygrass", "stick", "stone-"):
                        s.host(f"take {larder} {what}")
                s.host(f"stuff {larder} {max(0, s.host(f'stuff {larder} 99 {bread}:32') - 3)} {bread}:32")

        def look(eat=True):
            nonlocal told, called, counted, owned
            c.look()
            food(eat)
            here = near(s, c.at)
            lives = [p for p in here if p["Village"]]
            if time.time() - counted > 240:
                counted = time.time()
                lie = {x: s.host(f"chest {x}") for x in chests()}
                hold = {p["Name"]: sum((p["Pack"] or {}).get(k, 0) for k in ("cob-none", "game:cob-none")) for p in lives}
                works = {b["Id"][:4]: (b["Pattern"] or b["Plan"], b["Left"]) for b in s.host("works")}
                for k, (plan, left) in works.items():
                    if k not in places:
                        print(f"  {c.since():>5} s  They want this: {plan} {k}, {left} parts", flush=True)
                for k in [k for k in places if k not in works]:
                    print(f"  {c.since():>5} s  Nobody works any more at: {places.pop(k)[0]} {k}", flush=True)
                places.update(works)
                now = land()[0]
                assert owned <= now, f"They lost land: {owned - now}"
                if now != owned:
                    print(f"  {c.since():>5} s  Their land has {len(now)} plots now, {len(lives)} people live there", flush=True)
                owned = now
                print(f"  {c.since():>5} s  cob: {sum(g.get('cob-none', 0) for g in lie.values())} in chests, {sum(hold.values())} in hands {({n: h for n, h in hold.items() if h} or '')}", flush=True)
            for p in lives:
                work[p["Name"]] += not p["Now"]["activity"].startswith(("Strolling", "Resting", "Sleeping", "Visiting", "Greeting"))
            if len(lives) != told:
                told = len(lives)
                print(f"  {c.since():>5} s  {told} people live there: {', '.join(sorted(p['Name'] + ' ' + p['Now']['trade'].lower() for p in lives))}", flush=True)
            # Nobody waits a whole day for the next one.
            state = s.host("arrivals")[0]
            if state["Goal"] == "guest" and not state["Waiting"] and len(here) == len(lives) and time.time() - called > 60:
                called = time.time()
                trades = Counter(p["Now"]["trade"].lower() for p in lives)
                print(f"  {c.since():>5} s  There is a free bed. {s.host(f'call {ORDER[len(lives) % len(ORDER)]} {c.x},{c.z}')} comes. {dict(trades)}", flush=True)
            return len(lives)

        def text():
            return [l for l in s.text().splitlines() if re.search(r"Village: .* wants a house for", l)]
        wait(lambda: look() >= 11, 14400, "eleven people", 5)
        print(f"PASS after {c.since()} s eleven people live there", flush=True)
        # What they have begun they finish. After that nothing new.
        wait(lambda: look(False) and s.host("arrivals")[0]["Goal"] == "food", 5400, "them to say that they want more food", 5)
        before, since = len(text()), time.time()
        while time.time() - since < 780:  # Longer than a quarter of a day, which is how often they think of a house.
            look(False)
            assert len(text()) == before, text()[-1]
            time.sleep(5)
        print(f"PASS after {c.since()} s they have no food, say so, and begin no house", flush=True)
        wait(lambda: look() and len(text()) > before, 1800, "a house for more people", 5)
        print(f"PASS after {c.since()} s the food is there, and they want a house for more: {text()[-1].split('] ')[-1]}", flush=True)
        wait(lambda: look() >= people, 3600 * (people - 11), f"{people} people", 5)
        beds = [p["Home"] for p in near(s, c.at) if p["Village"]]
        assert len(set(beds)) == len(beds) and all(beds), beds
        has = {p["Name"]: (p["Now"]["trade"], s.host(f"timetable {p['Id']}")) for p in near(s, c.at) if p["Village"] and p["Id"] not in first}
        assert has and all(d == ("" if t == "Guard" else timetable.DAYS["day"]) for t, d in has.values()), has
        print(f"PASS the {len(has)} who came later have the day for newcomers, and only guards among them share day and night", flush=True)
        # #539. Whoever came later has a place behind the wall as well.
        lies = s.host("inside")
        if isinstance(lies, dict):
            done = s.host("ring progress")
            print(f"  The wall has {done['Count']} pieces, and {len(done['Done'])} stand. Inside: {', '.join(sorted(lies['Inside']))}. Outside: {', '.join(sorted(lies['Outside'])) or 'nothing'}", flush=True)
            assert lies["Beds"] == lies["People"], f"Only {lies['Beds']} of {lies['People']} people sleep behind the wall."
            print(f"PASS all {lies['People']} sleep behind the wall, on {lies['Land']} blocks of land", flush=True)
        else:
            print(f"  They have no wall yet: {lies}", flush=True)
        # #873. The land has grown with them.
        plots, due, stand = land()
        assert len(plots) >= due and had <= plots, (len(plots), due)
        seen, todo = set(), [min(plots)]
        while todo:
            if (p := todo.pop()) in plots and p not in seen:
                seen.add(p)
                todo += [(p[0] + 1, p[1]), (p[0] - 1, p[1]), (p[0], p[1] + 1), (p[0], p[1] - 1)]
        assert seen == plots, "Their land is in more than one piece."
        outside = [(plan, at - plots) for plan, state, at in stand if at - plots and not plan.startswith("wall")]
        assert not outside, outside
        on = sorted(plan for plan, state, at in stand if at & (plots - had))
        print(f"PASS {people} people have {len(plots)} plots, {len(plots - had)} of them new, all in one piece, and nothing that stands is outside. On the new ones: {', '.join(on) or 'nothing yet'}", flush=True)
        s.host("pace start")
        for _ in range(12):
            look()
            time.sleep(5)
        pace = s.host("pace stop")
        print(f"PASS after {c.since()} s {people} people live there, each with a bed. Looks at which they were at work: {dict(work)}. {pace}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *map(int, sys.argv[3:]))

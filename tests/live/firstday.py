"""The first day in Survival (#904). A player founds a village, puts down a bed and hires a builder. There is no chest, no metal and no house, and the player never says a word. The builder has to put up the
first cottage of cob and thatch. Its door and the wood for its fireplace wait for a saw and somebody who fells trees. When both are there, the cottage
is finished, and the next house begins by itself.

    python -B tests/live/firstday.py <engine folder> [hours [chest | soon]]

With "chest" an empty chest stands there and no reeds grow near. Then the builder gathers into that chest. That trial ends when the cottage stands
apart from these two, because the rest is the same.

With "soon" the walls and the roof lie in the basket as soon as it is woven, and grass for the bed. Then the trial takes about 25 minutes instead of 50.

When nothing has moved on for three hours of a day, or half of that with "soon", the trial fails and says what is missing. Nothing hunts anybody in this
world: the bed is under the open sky, and what comes at night has trials of its own (#931).
"""
from pathlib import Path
import sys
import time

from newcomers import World
from ownvillage import hiring
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/firstday", 48248
STILL = 3  # Hours of the day in the game.
QUIET = "Strolling", "Approaching", "Crossing", "Visiting", "Greeting", "Watching", "Chatting", "Seeking", "Walking"


class Calm(World):
    rules = {"creatureHostility": "off"}  # From the beginning. The mod reads it only when the world opens, and "peace" comes later.


def main(engine, hours=60, way=""):
    hours, s, chest, soon = float(hours), Calm(engine, HOME, PORT), way == "chest", way == "soon"
    most_still = STILL / 2 if soon else STILL
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    seen = {}
    clock = lambda: s.host("hour")  # noqa: E731

    def passed(what, words):
        if what not in seen:
            seen[what] = clock()
            print(f"PASS after {seen[what] - began:.1f} hours {words}", flush=True)
    try:
        s.start()
        uneven, (x, y, z) = s.meadow()
        print(f"A meadow at {x}, {y}, {z}, {uneven:.1f} blocks uneven", flush=True)
        ground = lambda i, j: s.host(f"lay {i},{j} 0 1")[0][0] + 1  # noqa: E731
        s.join(FOUNDER, (x, y, z), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("worldconfig creatureHostility", "off")
        s.do("time set 9", "time set")  # A night owl gets up now, and everybody else has been up for a while.
        s.do("time calendarspeedmul " + ("0.25" if soon else "0.5"), "")
        s.host("rain 0")
        s.do("villagepact found Dale", "Founded Dale.")
        s.do("villagepact newcomer off", "Nobody new comes to Dale.")
        for i in range(0 if chest else 5):  # Meadows have no water. This is what grows beside a pond.
            for j in range(6):
                h = ground(x + 16 + i, z + j)
                s.host(f"set game:tallplant-coopersreed-land-normal-free {x + 16 + i},{h},{z + j} {x + 16 + i},{h},{z + j}")
        if chest:
            first = x - 3, ground(x - 3, z - 8), z - 8
            s.host(f"set game:chest-south {spot(first)} {spot(first)}")
        hire = hiring(s, x, z, ground)
        bed = x, ground(x, z + 6), z + 6
        began = clock()
        thea = hire("thea", "builder", bed)
        away = (x + 10, z + 10) if soon else (x + 2, z - 4)
        s.host(f"move {FOUNDER} {away[0]},{ground(*away) + 1},{away[1]}", 60)
        area = f"{x - 48},{y - 12},{z - 48} {x + 48},{y + 16},{z + 48}"
        last, told = None, {}

        def look():
            nonlocal last
            s.healthy()
            for p in s.host("people"):
                now = p["Now"]["activity"] or "", p["Now"]["lacking"] or ""
                if now != told.get(p["Id"]) and not now[0].startswith(QUIET):
                    print(f"  {clock() - began:5.1f} h  {p['Name']}: {now[0]}" + (f" ({now[1]})" if now[1] and now[1] != now[0] else "") + f" {p['Pack'] or ''}", flush=True)
                told[p["Id"]] = now
                last = now if p["Id"] == thea else last
                if p["Id"] == thea and f"{FOUNDER} stands where the next " in " ".join(now):  # #931. They say so, and a player who reads it steps aside.
                    print(f"  {clock() - began:5.1f} h  The player is in the way of the house, and steps aside", flush=True)
                    s.host(f"move {FOUNDER} {x + 10},{ground(x + 10, z + 10) + 1},{z + 10}", 60)
            return s.host(f"estate {FOUNDER} {thea} {{}}")["Reply"]["Places"]

        def until(done, words, most):
            """Only the hours from 7 to 20 count for those in which nothing moves on, and only when somebody is up: a night owl sleeps until nine."""
            now = start = clock()
            still, before = 0.0, None
            while not (got := done(places := look())):
                then, now = now, clock()
                state = [(b["Plan"], b["Left"]) for b in s.host("works")], [(p["Plan"], p["State"]) for p in places], [p["Pack"] for p in s.host("people")]
                still = 0.0 if state != before else still + (now - then if 7 <= now % 24 < 20 and not all((p["Now"]["activity"] or "").startswith("Sleeping") for p in s.host("people")) else 0)
                before = state
                assert state[2], f"FAIL Nobody lives here any more, and there is no {words}: {last}, {state}"
                assert still < most_still, f"FAIL Nothing has moved on for {most_still} hours, and there is no {words}: {last}, {state}"
                assert now - start < most, f"FAIL After {most} hours there is still no {words}: {last}, {state}"
                time.sleep(4)
            return got

        until(lambda now: any(p["Plan"] == "home" for p in now), "plan for a house", 6)
        passed("planned", "the builder plans the first cottage without being asked")
        assert ("has no saw yet and wants a cottage" if chest else "wants a first cottage") in s.text(), "They plan a house, but not the cottage"
        if not chest:
            basket = until(lambda _: s.host(f"find {area} stationarybasket-east"), "basket", 12)
            passed("basket", f"the builder has woven a basket: {basket}")
            if soon:
                s.host(f"fill {basket[0]} cob-none:40 slantedroofing-thatch-east-free:22 slantedroofingridge-thatch-ns-free:6 drygrass:32")
                print(f"  The walls, the roof and grass for a bed lie in it: {s.host('chest ' + basket[0])}", flush=True)
        left = lambda: next((b["Left"] for b in s.host("works") if b["Plan"] == "home"), 0)  # noqa: E731
        whole, lowest = left(), None
        assert whole > 20, f"Nobody builds a cottage: {s.host('works')}"

        def nearly(_):
            nonlocal lowest
            now = left()
            if lowest is None or now < lowest - 9:
                lowest = now
                print(f"  {clock() - began:5.1f} h  {now} of {whole} parts are missing", flush=True)
            return now <= 2 and "solid door" in " ".join(last or ())
        until(nearly, "cottage that only lacks its door and its fire", hours)
        assert left() < 2 or "firewood" in last[1] + last[0], f"Something else is missing: {last}"
        assert not s.host(f"find {area} door-"), "There is a door, and nobody can have made it"
        passed("door", f"the cottage stands apart from what only a saw and an axe can make: {last}")
        assert any(p["Home"] for p in s.host("people")), "Nobody has a bed"
        beds = [p["Home"] for p in s.host("people")]
        print(f"  Beds: {beds}", flush=True)

        if not chest:  # From here on both of them are the same.
            # Now a saw comes, and somebody who fells trees.
            store = x - 6, ground(x - 6, z - 11), z - 11
            for n, goods in enumerate(("saw-copper:1 axe-felling-copper:1 hammer-copper:1", "axe-felling-copper:1", "")):
                at = store[0] + 3 * n, ground(store[0] + 3 * n, store[2]), store[2]
                s.host(f"set game:chest-south {spot(at)} {spot(at)}")
                if goods:
                    s.host(f"fill {spot(at)} {goods}")
            hiring(s, x - 7, z + 12, ground)("ivo", "arborist", (x - 6, ground(x - 6, z + 6), z + 6))  # Where the first one came from stands the cottage now.
            until(lambda now: any(p["Plan"] == "home" and p["State"] == "stands" for p in now), "finished cottage", hours)
            passed("stands", "with a saw and a wood cutter the cottage gets its door and its fireplace")
            until(lambda now: sum(p["Plan"] == "home" for p in now) > 1, "second house", hours)
            passed("second", "the next house begins by itself")
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

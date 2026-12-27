"""#528, #602: a community builds more than one thing at a time.

    python -B tests/live/works.py <engine folder> <saved world> [hole]

A second builder comes to live in the camp. From then on each of the two has a building of their own, and both get on with it in the same days. What they need lies with the wood cutter, so that
nobody waits for trees. Both buildings get done, and nothing is built twice.

With "hole" there is one builder, and the whole wall stands. As soon as a house has begun somebody takes a few logs out of the wall, in the evening. The only guard stays up and keeps watch at the hole.
The hole is closed first, and then the house gets done.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
from walls import trunk_of

HOME, PORT = ROOT / "run/works", 48066


class Site:
    """The camp of a saved world, and what happens there."""

    def __init__(self, engine, saved, home, port, newcomers):
        self.s = Wild(engine, home, port)
        self.saved = saved
        for folder in ("Saves", "ModData"):
            shutil.copytree(Path(saved) / folder, self.s.data / folder, dirs_exist_ok=True)
        self.told, self.seen, self.began, self.row, self.moved = {}, 0, time.time(), [], 0
        self.settings(newcomers)

    def settings(self, newcomers):
        config = self.s.data / "ModConfig/villagers.json"
        config.parent.mkdir(parents=True, exist_ok=True)
        config.write_text('{"Villages": 1, "Newcomers": %s}' % str(newcomers).lower(), "utf-8")

    def begin(self, hour=8):
        s = self.s
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do(f"time set {hour}", "time set")
        self.at = max(camps(s), key=lambda c: "people" in c[1])[0]
        visit(s, self.at)
        settled(s, self.at)
        s.host("peace")
        s.host("rain 0")
        s.host("protects 2")
        s.host("forest 0")
        self.x, self.y, self.z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), self.at))
        self.trunk = trunk_of(Path(self.saved), (self.x, self.y, self.z))
        chests = s.host(f"find {self.x - 48},{self.y - 24},{self.z - 48} {self.x + 48},{self.y + 24},{self.z + 48} chest-")
        # The one with the most logs in it is that of the wood cutter.
        self.store = max((c for c in chests if c != self.trunk), key=lambda c: sum(n for k, n in s.host(f"chest {c}").items() if k.startswith("log-")))

    def since(self):
        return f"{time.time() - self.began:.0f}"

    def look(self):
        s = self.s
        s.host(f"calm {self.x},{self.z} 100")
        now = {p["Name"]: p for p in near(s, self.at)}
        for n, p in now.items():
            if p["Now"]["trade"] in ("Builder", "Arborist", "Wood cutter") and self.told.get(n) != p["Now"]["activity"]:
                self.told[n] = p["Now"]["activity"]
                if not self.told[n].startswith(("Strolling", "Crossing", "Approaching", "Visiting")):
                    print(f"  {self.since():>5} s  {n}: {self.told[n][:150]} {p['Pack'] or ''}", flush=True)
        lines = [l.split("] ", 1)[-1].strip() for l in s.text().splitlines() if "Village: " in l]
        for l in lines[self.seen:]:
            assert not any(bad in l for bad in ("gives up", "waits with a piece", "leaves an old house", "another line for the wall")), l
            print(f"  {self.since():>5} s  * {l[:200]}", flush=True)
        self.seen = len(lines)
        s.healthy()
        has = s.host(f"chest {self.store}")
        for code, least, stack in (("log-placed-birch-ud", 64, 32), ("drygrass", 128, 64)):
            if has.get(code, 0) < least:
                s.host(f"stuff {self.store} 3 {code}:{stack}")
        return now


    def works(self):
        """What they build, in its order. It only changes for a roof or a hole in the wall."""
        now = self.s.host("works")
        row = [w["Id"] for w in now]
        if [i for i in self.row if i in row] != [i for i in row if i in self.row]:
            self.moved += 1
            print(f"  {self.since():>5} s  another order: {[(w['Plan'], w['Left']) for w in now]}", flush=True)
            assert (now[0]["Plan"] == "home" or now[0]["Mends"]) and self.moved < 6, (self.row, now)
        self.row = row
        return now


def two(engine, saved):
    c = Site(engine, saved, HOME, PORT, False)
    s = c.s
    try:
        c.begin()
        name = s.host(f"call builder {c.x},{c.z}")
        print("  a second builder comes:", name, flush=True)
        builders = lambda: sorted(p["Who"].split()[0] for p in c.look().values() if p["Now"]["trade"] == "Builder" and p["Home"])
        wait(lambda: len(builders()) == 2, 1200, "the second builder to live there", 3)
        print(f"PASS after {c.since()} s two builders live there", flush=True)
        s.do("autosavenow", "")
        time.sleep(4)
        s.stop()
        c.settings(True)  # Now more people may come, so they want more houses.
        c.seen = 0
        c.begin()
        whose, left, moves, ended = {}, {}, [], []

        def both():
            now = {w["Id"]: w for w in c.works()}
            for w in now.values():
                whose[w["Id"]] = (w["Plan"], w["Person"])
                if left.get(w["Id"], w["Left"] + 1) > w["Left"]:
                    print(f"  {c.since():>5} s  {w['Plan']}: {w['Left']} parts are missing", flush=True) if w["Left"] % 10 == 0 or w["Id"] not in left else None
                    if w["Id"] in left and w["Person"] in w["By"]:
                        moves.append((time.time(), w["Id"]))
                left[w["Id"]] = w["Left"]
            for gone in set(left) - set(now) - {e for _, e in ended}:
                ended.append((time.time(), gone))
                print(f"  {c.since():>5} s  the {whose[gone][0]} is done", flush=True)
            c.look()
            return now

        def side():
            now = both()
            return len({w["Person"] for w in now.values()}) == 2 and now
        pair = wait(side, 3000, "each of them to have a building", 1)
        print(f"PASS after {c.since()} s each builder has one: {[(w['Plan'], w['Left']) for w in pair.values()]}", flush=True)

        def together():
            both()
            # Within five minutes both of them were at their own building, and something was added to each.
            new = [(t, whose[i][1]) for t, i in moves if time.time() - t < 300]
            return len({p for _, p in new}) == 2
        wait(together, 3000, "both buildings to get on", 1)
        print(f"PASS after {c.since()} s both got on within five minutes", flush=True)
        wait(lambda: both() is not None and len({whose[i][1] for _, i in ended}) == 2, 5400, "both builders to finish one", 1)
        plans = [whose[i] for _, i in ended]
        print(f"PASS after {c.since()} s both have finished one: {[p for p, _ in plans]}", flush=True)
        s.do("autosavenow", "")
        time.sleep(4)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


def hole(engine, saved):
    c = Site(engine, saved, HOME.with_name("works-hole"), PORT + 4, True)
    s = c.s
    try:
        c.begin()
        print("  asked", s.host("line"), flush=True)
        again = 0

        def wanted():
            nonlocal again
            c.look()
            if s.text().count(" draws its wall again") > again:
                again += 1
                s.host("line")
            return " wants a wall" in s.text()
        wait(wanted, 900, "them to want a wall", 3)
        ring = s.host("ring")
        logs = sorted(map(tuple, ring["Trunks"]))
        print(f"PASS after {c.since()} s the whole wall stands, with {len(logs)} logs", flush=True)

        def house():
            c.look()
            return next((w for w in c.works() if w["Plan"] == "home" and w["Left"] > 40), None)
        h = wait(house, 3600, "them to begin a house", 2)
        print(f"PASS after {c.since()} s they have begun a house, and {h['Left']} parts are missing", flush=True)
        s.do("time set 19", "time set")
        far = max(logs, key=lambda t: min(abs(t[0] - a) + abs(t[2] - b) for a, _, b in ring["Gate"]))
        gone = [t for t in logs if abs(t[0] - far[0]) + abs(t[2] - far[2]) <= 2]
        for t in gone:
            s.host("set air {0},{1},{2} {0},{1},{2}".format(*t))
        began = time.time()
        print(f"  {c.since():>5} s  {len(gone)} logs are gone at {far}", flush=True)
        first = lambda: c.look() and (w := c.works()) and w[0]["Mends"] and len(w) > 1
        wait(first, 900, "the hole to come before the house", 2)
        print(f"PASS after {time.time() - began:.0f} s more the hole comes before the house", flush=True)

        watched = []

        def closed():
            now = c.look()
            clock = float(s.host("hour")) % 24
            if clock > 21 or clock < 4:
                for n, p in now.items():
                    if p["Now"]["trade"] == "Guard" and not p.get("Asleep"):
                        watched.append(min(abs(p["X"] - t[0]) + abs(p["Z"] - t[2]) for t in gone) <= 20)
            assert any(w["Id"] == h["Id"] for w in s.host("works")), "The house was done before the hole."
            return all(s.host("cells {0},{1},{2} {0},{1},{2}".format(*t)) for t in gone)
        wait(closed, 3600, "the hole to be closed", 2)
        print(f"PASS after {time.time() - began:.0f} s more the hole is closed, and the house still waits: {[(w['Plan'], w['Left']) for w in s.host('works')]}", flush=True)
        assert watched and sum(watched) > len(watched) * .7, f"The guard was at the hole {sum(watched)} of {len(watched)} times."
        print(f"PASS at night the guard was at the hole {sum(watched)} of {len(watched)} times", flush=True)
        wait(lambda: c.look() and all(w["Id"] != h["Id"] for w in s.host("works")), 5400, "the house to be done", 3)
        print(f"PASS after {c.since()} s the house is done as well", flush=True)
        s.do("autosavenow", "")
        time.sleep(4)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit("Give the folder that holds SocietySim.Cli.dll and a saved world.")
    (hole if "hole" in sys.argv[3:] else two)(Path(sys.argv[1]).resolve(), sys.argv[2])

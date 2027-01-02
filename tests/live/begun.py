"""The founder begins a house where the villagers have planned one of theirs, and lays only the first row of stone. They look for another place, with room
around it, and still do after a restart. Land that the founder has claimed counts from the first moment, also without anything on it. A claim around
the whole village protects it, and they go on building there (#911).

    python -B tests/live/begun.py <engine folder> <saved world with village.json>
"""
from pathlib import Path
import sys
import time

from newcomers import World
from server import FOUNDER, ROOT, wait
from sharedchest import settled

HOME, PORT = ROOT / "run/begun", 48276
ROOM = 3
WIDE, DEEP = 9, 7


def cells(rows):
    return frozenset((rows[n] + i, rows[n + 1]) for n in range(0, len(rows), 3) for i in range(rows[n + 2]))


def around(ground, room=ROOM):
    return {(x + a, z + b) for x, z in ground for a in range(-room, room + 1) for b in range(-room, room + 1)}


def main(engine, saved):
    s = World(engine, HOME, PORT)
    x, y, z = settled(s, saved)

    def morning():
        s.start()
        s.join(FOUNDER, (x + 2, y + 1, z - 4), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("rain 0")
        s.do("time set 23", "time set")  # Everybody sleeps, so nobody begins with what is only planned.
        s.do("time calendarspeedmul 0.1", "0.1")

    def planned():
        who = next(p["Id"] for p in s.host("people"))
        return {cells(p["Rows"]) for p in s.host(f"estate {FOUNDER} {who} {{}}")["Reply"]["Places"] if p["State"] == "builds"}

    def ask():
        """The founder asks for a house for two. The ground that it takes."""
        had = planned()
        s.do("villagepact home 2", "thinking about a house")
        new = wait(lambda: planned() - had, 120, "a place for the house", 1)
        s.healthy()
        assert len(new) == 1, new
        house = next(iter(new))
        print(f"  A house is planned from {min(house)} to {max(house)}", flush=True)
        return house

    def stays(house, seconds, what):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            assert house in planned(), "They have given the house up after " + what
            time.sleep(1)
        print(f"PASS {what} changes nothing", flush=True)

    def gives_way(house, what):
        wait(lambda: house not in planned(), 40, "another place, after " + what, 1)
        s.healthy()
        print(f"PASS after {what} they look for another place", flush=True)

    height = lambda i, j: s.host(f"lay {i},{j} 0 1")[0][0] + 1  # noqa: E731
    middle = lambda house: (sum(a for a, _ in house) // len(house), sum(b for _, b in house) // len(house))  # noqa: E731
    try:
        morning()
        first = ask()
        i, j = middle(first)
        west, north = i - WIDE // 2, j - DEEP // 2
        line = [(west + a, north + b) for a in range(WIDE) for b in range(DEEP) if a in (0, WIDE - 1) or b in (0, DEEP - 1)]

        def lay(places):
            for a, b in places:
                said = s.host(f"put {FOUNDER} game:cobblestone-granite {a},{height(a, b)},{b}")
                assert said.startswith("game:cobblestone"), said
        lay(line[:5])
        stays(first, 12, "a few blocks")
        lay(line[5:])
        gives_way(first, f"the first row of a house of {WIDE} by {DEEP} blocks")
        site = {(west + a, north + b) for a in range(WIDE) for b in range(DEEP)}
        second = ask()
        assert not second & around(site), f"Too close: {sorted(second & around(site))}"
        print("PASS the next house leaves it alone, with room around it", flush=True)

        s.stop()
        morning()
        assert second in planned(), "What was planned is gone after the restart."
        third = ask()
        assert not third & around(site), f"Too close after the restart: {sorted(third & around(site))}"
        print("PASS they still know it after a restart", flush=True)

        plot = min(a for a, _ in third), min(b for _, b in third), max(a for a, _ in third) + 1, max(b for _, b in third) + 1
        s.host(f"claim {plot[0]},{y - 10},{plot[1]} {plot[2]},{y + 20},{plot[3]} {FOUNDER}")
        gives_way(third, "a claim of the founder with nothing on it")
        fourth = ask()
        assert not fourth & around(third), f"Too close to the claim: {sorted(fourth & around(third))}"
        assert not fourth & around(site), f"Too close to the first row: {sorted(fourth & around(site))}"
        print("PASS the next one leaves the claim alone too", flush=True)
        s.host(f"claim {x - 60},{y - 10},{z - 60} {x + 60},{y + 20},{z + 60} {FOUNDER}")
        stays(fourth, 12, "a claim around the whole village")
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

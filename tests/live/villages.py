"""Live trial: two villages of two players in one world (#278).

    python -B tests/live/villages.py <folder with SocietySim.Cli.dll> [<package from before>]

The first village begins with a version of the mod that knows only one, when its package is given. Then somebody else
founds a second one, not too close to it. People come to both of them, and nobody sees or changes what is not theirs.
"""
from pathlib import Path
import shutil
import sys
import time

from newcomers import World, arrival
from players import Village
from server import FOUNDER, GUEST, ROOT, spot, wait

HOME, PORT = ROOT / "run/villages", 47828


class Two(World, Village):
    def roster(self, who, expected="population"):
        return self.do("villagepact roster", expected, who)


def main(engine, before=None):
    s = Two(engine, HOME, PORT)
    mod = s.data / "Mods" / Path(s.package).name
    try:
        if before:
            shutil.copy(before, mod)
        s.start()
        _, oak = s.meadow()
        s.join(FOUNDER, oak, "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 2", "2")
        s.do("villagepact found Oak", "Founded Oak.")
        first, _, _ = arrival(s, oak, [], 90)
        s.do("time calendarspeedmul 0.2", "0.2")
        s.hire(first, oak, "builder")
        old = s.roster(FOUNDER)
        s.stop()
        shutil.copy(s.package, mod)
        s.settings(Founders="everyone")
        s.start()
        s.join(FOUNDER, oak)
        wait(lambda: first in s.people(), 60, "them to be there again", 1)
        assert s.roster(FOUNDER) == old, old
        print(f"PASS {'the village from before' if before else 'the first village'} goes on: {old}", flush=True)

        # Somebody else begins a village, and not on the same land.
        _, elm = s.meadow(east=448)
        assert max(abs(elm[0] - oak[0]), abs(elm[2] - oak[2])) >= 128, (oak, elm)
        s.join(GUEST, (oak[0] + 5, oak[1] + 5, oak[2]))
        s.host(f"mode {GUEST} Survival")
        s.do("villagepact found Old Elm", "This is too close to Oak.", GUEST)
        s.do("villagepact roster", "Only the founder of the village", GUEST)
        one = s.people()[first]["Id"]
        s.do(f"villagepact offer {one} home", "Only the founder of the village", GUEST)
        s.host(f"move {GUEST} {spot(elm)}", 90)
        s.do("villagepact found oak", "There is a village with the name oak already.", GUEST)
        s.do("villagepact found Old Elm", "Founded Old Elm.", GUEST)
        # Whoever lives in Oak stays there, wherever they walk.
        s.host(f"bring {one} {spot(elm)}")
        s.do(f"villagepact offer {one} home", "This resident lives in another village.", GUEST)
        s.host(f"load {oak[0] - 32},{oak[2] - 32} {oak[0] + 32},{oak[2] + 32}", 60)
        s.host(f"bring {one} {spot(oak)}")
        assert s.roster(FOUNDER) == old, "Somebody of Oak is in Old Elm."
        assert "population 0" in s.roster(GUEST) and s.roster(FOUNDER) == old
        far = elm[0] + 200, elm[1] + 10, elm[2]
        s.host(f"load {far[0] - 32},{far[2] - 32} {far[0] + 32},{far[2] + 32}", 120)
        s.host(f"move {GUEST} {far[0]},{s.host(f'lay {far[0]},{far[2]} 8 1')[8][8] or 120},{far[2]}", 60)
        s.do("villagepact found Ash", "You have a village already.", GUEST)
        assert "population 0" in s.roster(GUEST), "From far away it is their own village."
        s.host(f"move {GUEST} {spot(elm)}", 90)
        print("PASS a second player founds a village of their own, but not beside the first and no second one", flush=True)

        # People come to both.
        s.do("time calendarspeedmul 2", "2")
        second, said, _ = arrival(s, elm, [first], 120, GUEST)
        assert "a builder, comes to Old Elm" in said, said
        third, said, _ = arrival(s, oak, [first, second], 150)
        assert "a wood cutter, comes to Oak" in said, said
        s.do("time calendarspeedmul 0.2", "0.2")
        s.do("villagepact newcomer", f"Looking for a home in Oak: {third} (wood cutter).")
        s.do("villagepact newcomer", f"Looking for a home in Old Elm: {second} (builder).", GUEST)
        s.hire(second, elm, "builder", GUEST)
        assert s.roster(FOUNDER) == old, "Somebody of Old Elm is in Oak."
        new = s.roster(GUEST)
        assert "population 1" in new and new.split("builder")[0] != old.split("builder")[0], (old, new)
        print(f"PASS each village has its own people: {old} / {new}", flush=True)

        # What the windows show, and who may change it.
        maps = {who: s.map(who) for who in (FOUNDER, GUEST)}
        assert [m["Village"] for m in maps.values()] == ["Oak", "Old Elm"] and all(m["Mine"] for m in maps.values()), maps
        s.host(f"move {GUEST} {oak[0]},{oak[1]},{oak[2] + 3}", 90)
        there = s.map(GUEST)
        assert there["Village"] == "Oak" and not there["Mine"], there
        s.do(f"villagepact end {'0' * 32}", "Only the founder of the village", GUEST)
        s.host(f"move {GUEST} {spot(elm)}", 90)
        print("PASS the window shows the village where the player stands, and only its founder may change it", flush=True)

        s.healthy()
        s.stop()
        s.settings(MostVillagers=3)
        s.start()
        s.join(FOUNDER, oak)
        s.join(GUEST, elm)
        wait(lambda: set(s.people()) == {first, second, third}, 90, "all three to be there again", 1)
        assert s.roster(FOUNDER) == old and s.roster(GUEST) == new
        s.do("villagepact newcomer", f"Looking for a home in Oak: {third} (wood cutter).")
        s.do("villagepact newcomer", "this server allows no more than 3 villagers.", GUEST)
        s.do("time calendarspeedmul 20", "20")
        time.sleep(60)
        assert set(s.people()) == {first, second, third}, s.people()
        print("PASS after a restart both villages are the same, and the limit counts the people of both", flush=True)
        s.healthy()
        s.stop()
        print("PASS the server ends and leaves no engine behind. Report in", HOME, flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *(Path(p).resolve() for p in sys.argv[2:3]))

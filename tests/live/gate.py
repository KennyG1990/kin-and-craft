"""Live trial: a builder fetches everything through a gate in a fence, and closes it behind them (#242).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/gate.py run/local-01/engine

The chest with the materials stands in a fenced yard. First its only way in are two gates side by side in the south. Then
it is one rough gate in the west. As long as it is locked nobody can begin. Then this one stands open, and it has to stay open.
"""
from collections import Counter
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session
from house import DOOR, THEA, YARD, block, follow, goods
from meddle import STONE, order, parts, put
from timber import entity, hire

X, _, Z = YARD
PAIR = [(X - 1, 3, Z + 3), (X, 3, Z + 3)]
WEST = (X - 3, 3, Z)
RING = [(x, 3, z) for x in range(X - 3, X + 4) for z in range(Z - 3, Z + 4) if abs(x - X) == 3 or abs(z - Z) == 3]
DONE = "Finished the tall shed"


def main(simulation):
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "chest", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        s.command(f"testsite add:{STONE}:64,{STONE}:64,{STONE}:32,door-solid-oak:1,door-solid-oak:1,door-solid-oak:1", "Added ")
        for at in RING:
            put(s, at, "woodenfence-oak-ew-free")
        for at, side in zip(PAIR, ("right", "left")):
            put(s, at, f"woodenfencegate-oak-n-closed-{side}-free")
        s.aim((X + .5, 3.5, Z + 2), (X - 3, 7, Z + 9))
        s.photo("yard")

        def opened(gates):
            return tuple("-opened" in block(s, *g)["block"] for g in gates)

        def build(what, gates, away=0):
            """Orders a shed and follows it. Tells in which gates they were, and how often each was open."""
            given, crossed, states = goods(s), set(), Counter()

            def done(now):
                at = entity(s, THEA)
                here = (int(at["x"] // 1), 3, int(at["z"] // 1))
                crossed.update({here} & set(gates))
                states[opened(gates)] += 1
                return now.get("activity") == DONE and now.get("job") == "done"

            order(s, away)
            yield
            follow(s, done, 600, what)
            time.sleep(2)
            used = given - goods(s)
            assert used == Counter({STONE: len(parts()) - 2, "door-solid-oak": 1}), used
            assert all("gate" in block(s, *at)["block"] if at in gates else "woodenfence-" in block(s, *at)["block"] for at in RING), "A fence is gone."
            print(f"  {what}: in the gate {len(crossed)} times seen, open or not {dict(states)}", flush=True)
            assert any(any(both) for both in states), "Nobody opened a gate."

        for _ in build("the first shed", PAIR):
            pass
        assert not any(opened(PAIR)), "A gate is still open."
        print("PASS a builder goes through one of two gates and closes it again", flush=True)

        for at in PAIR:
            put(s, at, "woodenfence-oak-ew-free")
        put(s, WEST, "roughhewnfencegate-oak-w-closed-free")
        lock = ",".join(map(str, WEST))
        s.command("testsite lock:" + lock, "Locked True")
        # The materials lie behind the lock, so nobody can begin.
        s.choose((DOOR[0] - 11, DOOR[1] - .45, DOOR[2]), (DOOR[0] - 10.5, 3, DOOR[2] + 3.5), "villagepact house tall-shed", "can stand here")
        s.choose(YARD, (YARD[0] + 2.5, 3, YARD[2] - 3), "villagepact supply", "Selected supply")
        s.command("villagepact build", "is out of reach", refused=True)
        assert not any(opened([WEST])), "They opened a gate that is locked."
        s.command("testsite unlock:" + lock, "Locked False")
        for _ in build("the second shed", [WEST], -11):
            pass
        assert not any(opened([WEST])), "The gate is still open."
        print("PASS a locked gate is a wall, and after that they go through and close it", flush=True)

        put(s, WEST, "roughhewnfencegate-oak-w-opened-free")
        for _ in build("the third shed", [WEST], -22):
            pass
        assert all(opened([WEST])), "They closed a gate that somebody left open."
        s.photo("open")
        print("PASS a gate that stands open stays open", flush=True)
        s.healthy()
        s.stop()
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

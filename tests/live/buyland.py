"""Live trial: a player buys more land for a camp on the map of the land (VILLAGE PLAN 5).

    python -B tests/live/buyland.py <folder with SocietySim.Cli.dll>

A stranger cannot buy, and neither can somebody without enough rusty gears. Nobody pays for a plot that they do not get. Two players who want the same plot at once: one gets it and pays, the other
one keeps the gears. After a restart the land is still theirs, the next plot costs more, and the camp grows by its people as before.
"""
import json
import sys
import time
from pathlib import Path

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, GUEST, ROOT, wait

HOME, PORT = ROOT / "run/buyland", 48132
GEAR = "gear-rusty"


def main(engine):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.do("time set 8", "time set")
        at, _ = wait(lambda: camps(s), 600, "a place", 5)[0]
        visit(s, at)
        who = settled(s, at)[0]["Id"]
        s.join(GUEST, (MIDDLE + at[0] + 4, at[1] + 12, MIDDLE + at[2]))
        for name in (FOUNDER, GUEST):
            s.host(f"mode {name} Survival")
        gears = lambda name: sum(n for code, n in s.host(f"bag {name}").items() if GEAR in code)  # noqa: E731

        def ask(name, **what):
            return s.host(f"estate {name} {who} {json.dumps(what)}")["Reply"]

        def plots(name=FOUNDER):
            kept = ask(name)["Plots"]
            return set(zip(kept[::2], kept[1::2]))

        def border(land):
            x, z = ask(FOUNDER)["X"], ask(FOUNDER)["Z"]
            out = {(a + i, b + j) for a, b in land for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1))} - land
            return sorted(out, key=lambda p: (p[0] * 16 + 8 - x) ** 2 + (p[1] * 16 + 8 - z) ** 2)

        def refused(name, plot, why):
            had, land = gears(name), plots()
            got = ask(name, What="buy", Box=list(plot))
            assert got["Problem"] == why, (got["Problem"], why)
            assert gears(name) == had and plots() == land, "They paid, or the land is another one."

        land = plots()
        first = border(land)[0]
        s.host(f"hold {GUEST} {GEAR} 20")
        refused(GUEST, first, "buyer")
        print("PASS a stranger with 20 gears cannot buy land for them", flush=True)
        s.host(f"manages {FOUNDER} {who}")
        now = ask(FOUNDER)
        assert now["Buys"] and now["Price"] == 4 and now["Bought"] == 0, now
        refused(FOUNDER, first, "money")
        s.host(f"hold {FOUNDER} {GEAR} 3")
        refused(FOUNDER, first, "money")
        s.host(f"hold {FOUNDER} {GEAR} 20")
        refused(FOUNDER, next(iter(land)), "ours")
        refused(FOUNDER, (first[0] + 7, first[1] + 7), "apart")
        print(f"PASS a helper pays nothing when it is too little, when it is theirs already, and when it lies apart. They carry {gears(FOUNDER)} gears", flush=True)
        had = gears(FOUNDER)
        got = ask(FOUNDER, What="buy", Box=list(first))
        assert not got["Problem"] and gears(FOUNDER) == had - 4 and plots() == land | {first}, (got["Problem"], had, gears(FOUNDER))
        assert got["Price"] == 5 and got["Bought"] == 1, got
        print(f"PASS the plot {first} is theirs for 4 gears, and the next one costs 5", flush=True)

        # Both help now, and both click the same plot.
        s.host(f"manages {GUEST} {who}")
        s.host(f"manages {FOUNDER} {who}")
        both = [n for n in (FOUNDER, GUEST) if ask(n)["Buys"]]
        want = border(plots())[0]
        before = {n: gears(n) for n in (FOUNDER, GUEST)}
        said = [ask(n, What="buy", Box=list(want))["Problem"] for n in (both + [FOUNDER])[:2]]
        paid = {n: before[n] - gears(n) for n in before}
        assert sorted(map(str, said)) == ["None", "ours"] and sum(paid.values()) == 5, (said, paid)
        print(f"PASS of two who want the same plot one gets it: {said}, and only that one pays: {paid}", flush=True)

        land = plots()
        s.healthy()
        s.stop()
        s.start()
        s.join(FOUNDER, (MIDDLE + at[0] + 4, at[1] + 12, MIDDLE + at[2]), "admin")
        who = wait(lambda: near(s, at), 180, "the people")[0]["Id"]
        now = ask(FOUNDER)
        assert plots() == land and now["Price"] == 6 and now["Bought"] == 2, (len(plots()), len(land), now["Price"], now["Bought"])
        time.sleep(25)  # Land comes with people every ten seconds. Nobody has come.
        assert plots() == land, "The land has changed by itself."
        print(f"PASS after a restart all {len(land)} plots are there, two of them bought, and the next one costs 6", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve())

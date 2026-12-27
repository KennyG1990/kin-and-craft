"""Live trial: a camp begins nothing that it cannot finish when no tree is left around it (#409), and fells those outside first (#413).
Where one stood, another one grows, and so do the seeds that lie in a chest (#410).

    python -B tests/live/bare.py <folder with SocietySim.Cli.dll> <saved world> [afar|lonely]

The saved world is that of ahead.py: a camp that begins its next house within seconds, because everything for it lies in the
chests. This trial takes all trees and all timber away first. Then it puts some timber back. With afar it takes only the trees of
the village itself, and somebody has to bring logs from outside. With lonely the server starts again while somebody is on their way to a
tree outside, and the only player is so far on the other side that the land with the tree is not there. They put the axe back (#417).
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/bare", 47904


def main(engine, saved, afar=None):
    s = Wild(engine, HOME, PORT + 14 * (afar == "lonely"))
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false}', "utf-8")  # Nobody can come, so they want no house either.
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)

    def begin():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        return at
    wants = lambda: re.findall(r"wants (?:a house for .+ more|a store|a shelter|a pen)", s.text())  # noqa: E731
    try:
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), begin()))
        assert not wants(), wants()
        wide = 50 if afar else 94
        blocks = s.host(f"fell {x - wide},{y - 30},{z - wide} {x + wide},{y + 60},{z + wide}", 110)
        chests = s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-")
        logs = sum(s.host(f"take {c} log-placed-") for c in chests)
        print(f"{blocks} blocks of trees and {logs} logs are gone", flush=True)
        assert blocks > 100 and logs, (blocks, logs)
        s.host("peace")
        s.stop()
        config.write_text('{"Villages": 1}', "utf-8")
        at = begin()
        began, told = time.time(), {}
        if afar == "lonely":
            def cutter():
                s.host(f"calm {x},{z} 160")
                p = next(p for p in near(s, at, 160) if p["Now"]["trade"] == "Arborist")
                if told.get(p["Name"]) != (now := p["Now"]["activity"]):
                    told[p["Name"]] = now
                    print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                return p

            def leaves():
                p = cutter()
                if p["Now"]["activity"] != "Walking to the tree" or "axe-felling-copper" not in (p["Pack"] or {}):
                    return None
                return (tree := s.host(f"branch {p['Id']}")) and [int(n) for n in tree["At"].split(",")]
            tree = wait(leaves, 900, "somebody to go to a tree outside", .5)
            print(f"PASS they go to a tree {max(abs(tree[0] - x), abs(tree[2] - z))} blocks from the middle", flush=True)
            s.stop()
            s.start()
            s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
            s.host(f"mode {FOUNDER} Spectator")
            far = [c + (0 if abs(t - c) < 40 else -285 if t > c else 285) for c, t in ((x, tree[0]), (z, tree[2]))]
            s.host(f"move {FOUNDER} {far[0]},150,{far[1]}")
            wait(lambda: any(p["Now"]["trade"] == "Arborist" for p in near(s, at, 160)), 180, "the land of the camp", 1)
            began = time.time()
            wait(lambda: cutter()["Now"]["activity"] == "Waiting to go on with my order", 60, "them to miss the land with the tree", .5)
            wait(lambda: any("axe-felling-copper" in s.host(f"chest {c}") for c in chests), 180, "the axe to be in a chest again", 1)
            print(f"PASS after {time.time() - began:.0f} s the axe is in a chest again: {cutter()['Now']['activity']}", flush=True)
            s.host(f"move {FOUNDER} {x},150,{z}")
            wait(lambda: cutter()["Now"]["activity"] == "Felling marked timber", 600, "them to fell a tree when the player is back", .3)
            print(f"PASS after {time.time() - began:.0f} s, with the player back in the middle, they fell a tree", flush=True)
            s.healthy()
            return
        if afar:
            furthest = 0
            for seeds in (c for c in chests if "axe-felling-copper" not in s.host(f"chest {c}")):
                try:
                    s.host(f"fill {seeds} treeseed-birch:6")
                    break
                except AssertionError:  # It is full.
                    pass
            else:
                raise AssertionError("Every chest is full.")

            def brought():
                nonlocal furthest
                s.host(f"calm {x},{z} 160")
                for p in near(s, at, 160):
                    if told.get(p["Name"]) != (now := (p["Now"]["activity"], p["Now"]["lacking"])):
                        told[p["Name"]] = now
                        print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
                    if p["Now"]["job"] == "arborist":
                        furthest = max(furthest, abs(p["X"] - x), abs(p["Z"] - z))
                return sum(n for c in chests for k, n in s.host(f"chest {c}").items() if k.startswith("log-placed-"))
            logs = wait(brought, 900, "logs from a tree outside", 1)
            print(f"PASS after {time.time() - began:.0f} s {logs} logs from a tree outside are in a chest. The wood cutter was {furthest:.0f} blocks from the middle", flush=True)
            assert 45 < furthest < 92, furthest
            wait(wants, 600, "them to want another house", 2)
            print(f"PASS with that somebody {wants()[0]}", flush=True)
            land = f"cells {x - 92},{y - 26},{z - 92} {x + 92},{y + 28},{z + 92} sapling-"
            young = wait(lambda: brought() and s.host(land, 60), 900, "a new tree", 15)
            print(f"PASS they planted {young}", flush=True)
            left = lambda: s.host(f"chest {seeds}").get("treeseed-birch", 0)  # noqa: E731
            # They may have planted some of these already.
            young = wait(lambda: brought() and left() < 3 and len(t := s.host(land, 60)) >= 4 and t, 900, "the seeds in the chest to be planted too", 5)
            print(f"PASS {left()} of the six seeds in the chest are left, and {len(young)} young trees stand there", flush=True)
            assert len(young) >= 4, young
            assert all(max(abs(int(k.split(",")[0]) - x), abs(int(k.split(",")[2]) - z)) >= 21 for k in young), young
            grown = {}
            for day in range(1, 41):
                s.do("time add 1 days", "")
                time.sleep(3)
                s.host(f"calm {x},{z} 160")
                for k in young:
                    if (there := s.host(f"cells {k} {k}")) and (code := there.get(k, "")).startswith("log-grown-"):
                        grown.setdefault(k, (day, code))
                if grown:
                    break
            assert grown, "No tree grew within forty days."
            print(f"PASS a tree grew there: after how many days, and what: {grown}", flush=True)
            s.healthy()
            return
        while time.time() - began < 200:
            s.host(f"calm {x},{z} 100")
            here = near(s, at)
            for p in here:
                if told.get(p["Name"]) != (now := (p["Now"]["activity"], p["Now"]["lacking"])):
                    told[p["Name"]] = now
                    print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now}", flush=True)
            assert not wants(), wants()
            time.sleep(2)
        goals = {p["Now"]["goal"] for p in here}
        assert goals == {"bare"}, goals
        assert any("no grown tree" in (p["Now"]["lacking"] or "") for p in here), [p["Now"] for p in here]
        print("PASS without a tree and without timber they begin nothing, and say why", flush=True)
        put = 0
        for c in chests:  # Which of them the wood cutter uses is their choice, so there is some in each one with room for it.
            try:
                s.host(f"fill {c} " + " ".join(["log-placed-oak-ud:16"] * 4))
                put += 64
            except AssertionError:
                pass
        assert put, "Every chest is full."
        wait(wants, 180, "them to want another house", 1)
        s.healthy()
        print(f"PASS with {put} logs in the chests somebody {wants()[0]}", flush=True)
        (HOME / "report.json").write_text(json.dumps(dict(at=at, blocks=blocks, logs=logs)), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])

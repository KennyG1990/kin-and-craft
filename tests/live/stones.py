"""Live trial: a camp with nothing else to do lays stones on its paths (#439), and they stay part of its paths (#458).

    python -B tests/live/stones.py <folder with SocietySim.Cli.dll> <saved world>

The saved world has a camp with some houses and paths of bare earth. Nobody can come any more, so they want no other house. Their chest
gets stones and soil. Nobody gives an order. They have to lay the stones where most people walk, and every stone and every piece of earth
has to be somewhere afterwards. The server ends while somebody lays them. In the end all bare earth becomes a stone path at once, and then one of planks, as a
player would do it, and the paths of the village have to be as long as before.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/stones", 47966
EARTH, STONE = "packeddirt-trampledearth", "stonepath-free"


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    spot = {}

    def begin():
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        spot["at"] = at
        return [m + n for m, n in zip((MIDDLE, 0, MIDDLE), at)]

    def goods():
        """What lies in the chests, in packs and on the ground."""
        s.healthy()
        all_ = Counter(s.host(f"chests {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"))
        for p in near(s, spot["at"], 96):
            all_.update(p["Pack"] or {})
        return Counter({k: n for k, n in all_.items() if k.startswith(("stone-", "soil-")) or k in (EARTH, STONE)})

    def ground():
        """What the ground is made of. A stair of the path counts like a flat piece (#629)."""
        all_ = Counter(s.host(f"tally {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"))
        all_[STONE] += sum(n for k, n in all_.items() if k.startswith("stonepathstairs-"))
        return all_

    def length():
        """How many blocks the paths have, and how many doors have none."""
        found = re.findall(r"The paths of the village have (\d+) blocks. (\d+) doors have none", s.text() + "\n".join(p.read_text("utf-8", "replace") for p in (s.data / "Logs").glob("server-debug*")))
        return [int(n) for n in found[-1]] if found else None

    try:
        x, y, z = begin()
        s.do("time calendarspeedmul 0.1", "0.1")  # It stays day.
        before = wait(length, 90, "the village to look at its paths", 2)
        blocks = ground()
        print(f"The paths have {before[0]} blocks, {blocks[EARTH]} of them bare earth, and {blocks[STONE]} have stones. {before[1]} doors have none.", flush=True)
        assert blocks[EARTH] >= 8, "No bare earth is there, so this world shows nothing."
        # The stones lie where they put what they find. The earth from under their house lies in another chest, and they carry it over.
        lies = {c: s.host(f"chest {c}") for c in s.host(f"find {x - 12},{y - 4},{z - 12} {x + 12},{y + 6},{z + 12} chest-")}
        chest = max((c for c, g in lies.items() if not any(k.startswith("soil-") for k in g)), key=lambda c: sum(n for k, n in lies[c].items() if k.startswith(("log-", "flint"))))
        assert any(k.startswith(("log-", "flint")) for k in lies[chest]), ("No chest has what they find.", lies)
        for goods_ in ("drygrass", "soil-", "stick"):
            s.host(f"take {chest} {goods_}")
        s.host(f"fill {chest} stone-granite:64 stone-granite:64")
        print("Stones for them:", chest, s.host(f"chest {chest}"), flush=True)
        had, blocks, told, began, arms = goods(), ground(), {}, time.monotonic(), []
        print("In the chests and packs:", dict(had), flush=True)

        def look():
            for p in near(s, spot["at"], 96):
                now = p["Now"]["activity"]
                if now == "Laying a stone path":
                    arms.append(sum(n for k, n in (p["Pack"] or {}).items() if k.startswith("stone-")))
                if told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            if time.monotonic() - spot.get("steps", 0) > 120:
                spot["steps"] = time.monotonic()
                print(f"  {time.monotonic() - began:5.0f} s  How often each block of the paths was stepped on: {s.host('steps')}", flush=True)
            s.healthy()
            return [n for n, a in told.items() if a == "Laying a stone path"]

        def even(when):
            """Four stones and one soil are in each new block, and its earth is somewhere."""
            now, land = goods(), ground()
            new = land[STONE] - blocks[STONE]
            laid = new + now[STONE] - had[STONE]  # A flat piece that made room for a stair lies in a chest now.
            stones = [sum(n for k, n in g.items() if k.startswith("stone-")) for g in (had, now)]
            soil = [sum(n for k, n in g.items() if k.startswith("soil-")) for g in (had, now)]
            print(f"  {when}: {laid} blocks with stones. Stones {stones}, soil {soil}, earth {had[EARTH]} and {now[EARTH]}", flush=True)
            return laid, stones[1] - stones[0] >= -4 * laid and soil[1] - soil[0] >= -laid and now[EARTH] - had[EARTH] >= new
        who = wait(look, 1500, "somebody to lay stones", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s {who} lay stones, and nobody told them to", flush=True)
        wait(lambda: look() and ground()[STONE] >= blocks[STONE] + 2, 120, "the first stones", .5)
        s.stop()
        x, y, z = begin()
        laid, right = even("After the end of the server in the middle of it")
        assert right and laid >= 2, "Something is gone."
        print("PASS the server ended while they laid stones, and nothing is gone", flush=True)
        told.clear()
        most = blocks[EARTH]
        wait(lambda: look() is not None and ground()[STONE] >= blocks[STONE] + min(12, most // 2), 1500, "twelve blocks of it", 3)
        wait(lambda: look() == [] and not any("stone path" in (a or "") or "new path" in (a or "") for a in told.values()), 300, "them to come home", 1)
        laid, right = even("Then")
        assert right, "Something is gone."
        assert any(a - b == 4 for a, b in zip(arms, arms[1:])), ("Nobody was seen to use four stones for one block.", arms)
        stones = {tuple(int(n) for n in c.split(",")) for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} stonepath")}
        lonely = [c for c in stones if not any(c != o and max(abs(c[0] - o[0]), abs(c[2] - o[2])) == 1 for o in stones)]
        assert len(lonely) <= 1, ("They lie here and there.", lonely)
        print(f"PASS {laid} blocks of path have stones, in one piece after the other, and nothing is gone", flush=True)

        # This camp is from before they had a chest for their finds, so the wood cutter shares theirs. They still fell trees.
        s.host(f"take {chest} log-")
        wait(lambda: look() is not None and any((a or "").startswith(("Walking to the tree", "Felling")) for a in told.values()), 900, "somebody to go for a tree", 1)
        print(f"PASS without logs somebody goes for a tree: { {n: a for n, a in told.items() if 'tree' in (a or '').lower()} }", flush=True)

        # A player lays stones on all the rest of it.
        # #458. The net of paths runs along what a player lays there: first stones, and then planks.
        lies, like = EARTH, STONE
        for block in (STONE, "woodenpath-birch-ns"):
            for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} {lies}"):
                s.host(f"set game:{block} {c} {c}")
            lies, like = STONE, block.split("-")[0]
            s.stop()
            for old in (s.data / "Logs").glob("server-debug*"):
                old.unlink()
            begin()
            after = wait(length, 120, "the village to look at its paths again", 2)
            print(f"  Before: {before[0]} blocks, {before[1]} doors without a path. With {like} everywhere: {after[0]} blocks, {after[1]} doors.", flush=True)
            assert after[0] >= before[0] * .85 and after[1] <= before[1], (before, after)
            paths = {tuple(int(n) for n in c.split(",")) for v in s.host("steps at") for c in v["At"]}
            laid = {(int(c.split(",")[0]), int(c.split(",")[2])) for c in s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} {like}")}
            assert len(laid) >= 20 and len(laid & paths) >= .9 * len(laid), (len(laid & paths), len(laid))
            print(f"PASS the paths of the village run along the {like}: {len(laid & paths)} of {len(laid)} of these blocks belong to them", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world with a camp.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2])

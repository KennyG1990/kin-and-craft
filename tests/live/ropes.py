"""Live trial: another mod brings a trade for villagers in a file, and nothing of this mod knows about it (#425).

    python -B tests/live/ropes.py <folder with SocietySim.Cli.dll> <saved world> [<assets of RopeWerks>]

The saved world is that of a camp. The mod in tests/live/Ropes has two coils of rope, their recipes, and the file. The log says what
is wrong with a second file, and that nobody can make some things. A rope maker comes to the camp and joins it. The twine for the first
coils lies in three chests, and the only knife is worn out, so they ask for one. A coil that somebody takes away is made again. For the
other kind they cut reeds, make rope of those and coils of that, and the roots stay in the ground. Then the server stops in the middle
of their work and goes on without that mod: they walk about, help the others and sleep. With the mod they make coils again.
With the assets of RopeWerks it is that mod, only without its machines.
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

HOME, PORT = ROOT / "run/ropes", 48042
MOD = ROOT / "tests/live/Ropes"


def main(engine, saved, real=None):
    s = Wild(engine, HOME.with_name("ropes" + "-real" * bool(real)), PORT + 4 * bool(real))
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    mod, flax, reed = s.data / "Mods/ropes", "villagetestropes:coil-flax", "villagetestropes:coil-reed"
    shutil.copytree(MOD, mod)
    if real:
        # The things themselves, without the code: no winches then.
        flax, reed = "ropewerks:coil-flax", "ropewerks:coil-reed"
        info = json.loads((mod / "modinfo.json").read_text("utf-8"))
        (mod / "modinfo.json").write_text(json.dumps({**info, "modid": "ropewerks"}), "utf-8")
        trades = mod / "assets/villagetestropes/config"
        shutil.copytree(trades, mod / "assets/ropewerks/config")
        shutil.rmtree(mod / "assets/villagetestropes")
        for part in ("itemtypes", "recipes", "lang"):
            shutil.copytree(Path(real) / part, mod / "assets/ropewerks" / part)
        for item in (mod / "assets/ropewerks/itemtypes").rglob("*.json"):
            item.write_text(re.sub(r'"?class"?\s*:\s*"[^"]*"\s*,', "", item.read_text("utf-8")), "utf-8")
        for recipe in (mod / "assets/ropewerks/recipes").rglob("*.json"):
            if recipe.stem in ("winch", "hinge"):
                recipe.unlink()
    began, told, ours = time.monotonic(), {}, [None]

    def begin():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        return at

    def look():
        now = {p["Name"]: p for p in near(s, at, 120)}
        if name in now and told.get(name) != (what := now[name]["Now"]["activity"]):
            told[name] = what
            print(f"  {time.monotonic() - began:5.0f} s  {name}: {what} {now[name]['Pack'] or ''}", flush=True)
        s.healthy(but=ours[0])
        return now

    def since():
        return round(time.monotonic() - began)

    def lies(code):
        look()
        return s.host(f"chests {area}").get(code.split(":")[-1], 0)
    name = None
    try:
        at = begin()
        said = [line.split("] ", 1)[-1] for line in s.text().splitlines() if "Villagers: " in line]
        print(*("  " + line[:230] for line in said), sep="\n", flush=True)
        assert any("rope maker" in line and flax in line and reed in line for line in said), said
        for part in ('"product", which means nothing', "coil-tarred", "coil-gold"):
            assert any(part in line for line in said), (part, said)
        print("PASS the log says what came of the files, and what is wrong with one of them", flush=True)
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        area = f"{x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48}"
        chests = s.host(f"find {area} chest-")
        for c in chests:
            for kind in ("flax", "rope", "cattail", "papyrus", "knife"):
                s.host(f"take {c} {kind}")
        for reeds in s.host(f"find {area} tallplant-"):
            s.host(f"set air {reeds} {reeds}")
        beds = {p["Home"] for p in near(s, at)}
        name = s.host(f"call ropemaker {x},{z}")
        print("On the way:", name, "to a camp with", len(beds), "people", flush=True)
        wait(lambda: look().get(name, {}).get("Village"), 600, "the rope maker to join", 2)
        them = look()[name]
        assert them["Now"]["trade"] == "Rope maker", them
        print(f"PASS after {since()} s a rope maker lives there", flush=True)

        # The twine lies in three chests. The only knife would break. A coil of RopeWerks takes nine pieces of twine and no knife.
        each = 9 if real else 4
        full = {c: s.host(f"chest {c}") for c in chests}
        rooms = sorted((c for c in chests if len(full[c]) <= 12), key=lambda c: -sum(full[c].values()))[:3]
        assert len(rooms) > 1, full
        heap = rooms[0]
        s.host(f"fill {heap} knife-generic-copper:1:2")
        # For the second and third coil they have to bring together what is left.
        share = (each + 2, each - 1, each - 1) if len(rooms) > 2 else (2 * each - 1, each + 1)
        for c, n in zip(rooms, share):
            s.host(f"fill {c} flaxtwine:{n}")
        assert sum(share) == 3 * each
        if not real:
            wait(lambda: "I need a knife" in (look()[name]["Now"].get("lacking") or ""), 600, "them to ask for a knife", 2)
            assert lies(flax) == 0
            print(f"PASS after {since()} s they ask for a knife: {look()[name]['Now']['lacking']!r}", flush=True)
        s.host(f"take {heap} knife")
        s.host(f"fill {heap} knife-generic-copper:1")
        whole, = s.host(f"wear {heap} knife")
        wait(lambda: lies(flax) >= 3, 900, "coils of flax rope", 2)
        assert (left := s.host(f"wear {heap} knife")) == [whole if real else whole - 6], (whole, left)
        print(f"PASS after {since()} s there are {lies(flax)} coils out of twine from {len(rooms)} chests, and the knife is worn by {0 if real else 6}", flush=True)

        # One of them is gone. They make one more, and not only when half of them are missing.
        def one_less(tight=False):
            chest = next(c for c in chests if any("coil-flax" in k for k in s.host(f"chest {c}")))
            count = next(n for k, n in s.host(f"chest {chest}").items() if "coil-flax" in k)
            s.host(f"take {chest} coil-flax")
            if count > 1:
                s.host(f"fill {chest} {flax.replace(':', '=')}:{count - 1}")
            if not tight:
                s.host(f"fill {heap} flaxtwine:{each}")
                return
            # The twine lies in two chests, and neither has a free slot, nor has the one that they work at. There is still room on top of the
            # twine. The others keep two free slots, or nobody in the camp could put down what they carry.
            two = [c for c in chests if s.host(f"stuff {c} 99 stone-chalk:64") > 0][:2]
            assert len(two) == 2, "There are no two chests with a free slot."
            for c, n in zip(two, (each // 2, each - each // 2)):
                s.host(f"fill {c} flaxtwine:{n}")
            mine = [c for c in chests if any("coil-" in k for k in s.host(f"chest {c}"))]
            print("Free slots now:", {c: s.host(f"stuff {c} {0 if c in two + mine else 2} stone-chalk:64") for c in chests}, flush=True)
        # Whoever has something in their hands could not put it down then.
        wait(lambda: (it := look()[name]) and not it["Pack"] and it["Now"]["job"] == "done" and "Making" not in it["Now"]["activity"], 600, "them to have nothing to do", .5)
        ours[0] = "Tool slot unavailable"  # Whoever is away with a tool right now finds its place taken.
        one_less(True)
        assert lies(flax) == 2, lies(flax)
        wait(lambda: lies(flax) >= 3, 600, "one more coil", 2)
        print(f"PASS after {since()} s the coil that was taken is made again, although the chests with the twine are full to the last slot", flush=True)
        for c in chests:
            s.host(f"take {c} stone-chalk")

        # #607. Somebody has used most of each coil. Those are no coils any more, so they make a new one as soon as there is twine for it.
        wait(lambda: (it := look()[name]) and not it["Pack"] and it["Now"]["job"] == "done" and "Making" not in it["Now"]["activity"], 600, "them to have nothing to do", .5)
        used = sum(s.host(f"mark {c} coil-flax blocks 2.5") for c in chests)
        assert used >= 3, used
        s.host(f"fill {heap} flaxtwine:{each}")
        wait(lambda: lies(flax) > used, 900, "a whole coil beside the used ones", 2)
        print(f"PASS after {since()} s there is a new coil beside the {used} that are used up but for a rest", flush=True)

        # Reeds grow some way off, and grow again as often as they are cut.
        ground = {}
        for k, v in s.host(f"cells {x - 30},{y - 8},{z - 30} {x + 30},{y + 8},{z + 30}").items():
            cx, cy, cz = map(int, k.split(","))
            if not v.startswith(("tallgrass", "flower", "loose", "fern")) and cy > ground.get((cx, cz), (-999, ""))[0]:
                ground[cx, cz] = (cy, v)
        spots = [(cx, h, cz) for (cx, cz), (h, v) in sorted(ground.items()) if 16 <= max(abs(cx - x), abs(cz - z)) <= 28
                 and all(ground.get((cx + i, cz + j), (0, ""))[1].startswith("soil-") and ground[cx + i, cz + j][0] == h for i in range(-1, 4) for j in range(-1, 4))]
        assert spots, "There is no level ground for reeds."
        a, h, b = spots[len(spots) // 2]
        a2, h2, b2 = max(spots, key=lambda p: abs(p[0] - a) + abs(p[2] - b))
        beds_of_reed = [f"{i},{j + 1},{k} {i + 2},{j + 1},{k + 2}" for i, j, k in ((a, h, b), (a2, h2, b2))]
        cut = 0

        def grow():
            for bed in beds_of_reed:
                s.host(f"set tallplant-coopersreed-land-normal-free {bed}")

        def coiled():
            nonlocal cut
            now = [v for bed in beds_of_reed for v in s.host(f"cells {bed} tallplant-").values()]
            assert len(now) == 18, ("a root is gone", now)
            # Three ropes out of six reeds each. The short pieces that this mod knows as well are of no use to anybody.
            gone = cut + sum("harvested" in v for v in now)
            assert 18 * lies(reed) <= gone, ("a coil out of too few reeds", lies(reed), gone)
            if all("harvested" in v for v in now):
                cut += 18
                grow()
            return lies(reed) >= 2
        grow()
        print("Reeds grow at", " and ".join(beds_of_reed), flush=True)
        wait(coiled, 1800, "two coils of reed rope", 3)
        print(f"PASS after {since()} s there are two coils of reed rope, out of {cut}+ reeds that they cut themselves, and every root is still there", flush=True)

        # Without that mod, and right in the middle of their work.
        one_less()
        wait(lambda: (does := look()[name]["Now"]["activity"]).startswith("Making") and "rope" in does, 600, "them to begin one more", .3)
        s.stop()
        away = s.home.with_name(s.home.name + "-away")
        shutil.rmtree(away, ignore_errors=True)
        shutil.move(mod, away)
        ours[0] = None
        at = begin()
        s.do("time set 9", "time set")
        said = [line.split("] ", 1)[-1] for line in s.text().splitlines() if "Villagers: " in line]
        assert len(said) == 1 and "no mod brings the trade ropemaker now" in said[0], said
        places = set()

        def about():
            them = look()[name]
            assert them["Village"] and them["Home"], them
            places.add((round(them["X"]), round(them["Z"])))
            return len(places) > 12 and not them["Pack"]
        wait(about, 300, "them to walk about with an empty pack", 1)
        print(f"PASS after {since()} s, without that mod, they walk about and help: {told[name]}", flush=True)
        s.do("time set 21", "time set")
        wait(lambda: look()[name]["Now"]["activity"] == "Sleeping", 900, "them to go to bed", 2)
        print(f"PASS after {since()} s they go to bed like everybody", flush=True)
        s.stop()
        shutil.move(away, mod)
        at = begin()
        s.do("time set 9", "time set")
        assert look()[name]["Now"]["trade"] == "Rope maker", look()[name]
        for c in chests:
            s.host(f"take {c} coil-")
        s.host(f"fill {heap} flaxtwine:30")
        wait(lambda: lies(flax) >= 3, 900, "coils after the mod came back", 2)
        print(f"PASS after {since()} s, with the mod again, there are new coils", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:4])

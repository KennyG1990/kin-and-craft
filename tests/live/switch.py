"""Live trial: an admin switches mods off and on that work with the villagers (#558).

    python -B tests/live/switch.py <folder with SocietySim.Cli.dll>

Three small mods bring something. The ropes follow their switch: a file says so, and a patch takes their recipes away while they rest.
The knots stand on the ropes. The third one brings a trade and has no switch. A rope maker lives in the village. The ropes are switched
off while they make a coil, and nothing changes until the server starts again. Then nobody makes coils, the twine is back in the chest and
the coils that were made are still there. Switched on again, they go on with their work. Then the ropes are taken out and come back, and at
last the file with the settings has a mistake in it.
"""
import json
import shutil
import sys
import time
from pathlib import Path

from ropehire import Hires
from ropes import MOD
from server import FOUNDER, ROOT, spot, wait
from untyped import GUEST

HOME, PORT = ROOT / "run/switch", 48054
ROPES, KNOTS, LOOSE = "villagetestropes", "villagetestknots", "villagetestloose"
THEIRS = "villagetesttheirs"  # By somebody else (#646).
FLAX = "coil-flax"


def write(path, what):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(what if isinstance(what, str) else json.dumps(what), "utf-8")


def content(folder, mod, name, needs=(), by="Moshine"):
    write(folder / "modinfo.json", {"type": "content", "modid": mod, "name": name, "version": "1.2.0", "side": "Universal", "authors": [by],
                                    "dependencies": {"game": "1.22.7", **{n: "*" for n in needs}}})


def main(engine):
    s = Hires(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    write(config, {"Villages": 0})
    ropes = s.data / "Mods/ropes"
    shutil.copytree(MOD, ropes)
    (ropes / f"assets/{ROPES}/config/villagertrades/wrong.json").unlink()
    write(ropes / f"assets/{ROPES}/config/villagerlink.json", {"about": "Ropes that hold."})
    write(ropes / f"assets/{ROPES}/patches/rest.json", [
        {"op": "add", "path": f"/{n}/enabled", "value": False, "file": f"{ROPES}:recipes/grid/coil.json",
         "condition": {"when": f"villagersOff-{ROPES}", "isValue": "true"}} for n in range(4)])
    content(s.data / "Mods/knots", KNOTS, "Knots for a trial", [ROPES])
    write(s.data / f"Mods/knots/assets/{KNOTS}/config/villagerlink.json", {"about": "Knots for those ropes."})
    content(s.data / "Mods/loose", LOOSE, "Baskets for a trial")
    write(s.data / f"Mods/loose/assets/{LOOSE}/config/villagertrades/basket.json", {"trade": "basketmaker", "name": "basket maker", "makes": ["game:rope"]})
    content(s.data / "Mods/theirs", THEIRS, "Mats by somebody else", by="Somebody")
    write(s.data / f"Mods/theirs/assets/{THEIRS}/config/villagerlink.json", {"about": "Mats of reed."})
    write(s.data / f"Mods/theirs/assets/{THEIRS}/config/villagertrades/mat.json", {"trade": "matmaker", "name": "mat maker", "makes": ["game:rope"]})
    began, told = time.monotonic(), []

    def since():
        return f"{time.monotonic() - began:.0f} s"

    def mods(who=FOUNDER):
        s.seen_mods = {m["Id"]: m for m in s.page(who)["Mods"]}
        return s.seen_mods

    def flip(who, mod, on):
        return s.page(who, "switch", mod, int(on))["Problem"]

    def begin():
        s.start()
        s.join(FOUNDER, middle or (512000, 150, 512000), "admin")
        s.host("peace")

    middle, name = None, None

    def busy():
        now = s.people()[name]
        if not told or told[-1] != now["Now"]["activity"]:
            told.append(now["Now"]["activity"])
            print(f"  {since():>6}  {name}: {told[-1]} {now['Pack'] or ''}", flush=True)
        s.healthy()
        return told[-1]

    try:
        begin()
        _, middle = s.meadow()
        s.host(f"leave {FOUNDER}")
        s.join(FOUNDER, middle, "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time set 9", "time set")
        assert s.page(FOUNDER, "found", "Oak")["Problem"] is None
        s.do("villagepact newcomer off", "Nobody new comes to Oak.")
        seen = mods()
        assert set(seen) == {ROPES, KNOTS, LOOSE} and all(m["Works"] and m["Next"] and m["Here"] for m in seen.values()), seen
        assert seen[ROPES]["Trades"] == ["rope maker"] and len(seen[ROPES]["Goods"]) == 2 and seen[ROPES]["About"] == "Ropes that hold.", seen
        assert not seen[LOOSE]["Follows"] and seen[KNOTS]["Trades"] == [] and all(m["Fault"] is None for m in seen.values()), seen
        assert s.host("rests") == {"Early": [], "Note": [], "World": None, "Recipes": 4}, s.host("rests")
        assert json.loads(config.read_text("utf-8"))["Mods"] == {ROPES: True, KNOTS: True, LOOSE: True}
        s.join(GUEST, middle)
        assert s.page(GUEST)["Admin"] is False  # Who has only just come hears nothing yet, and the page asks again.
        assert "Only an admin" in flip(GUEST, ROPES, False) and mods()[ROPES]["Wanted"]
        assert "no switch" in flip(FOUNDER, LOOSE, False)
        print(f"PASS after {since()} the page lists three mods and what they bring, and only an admin can switch one that has a switch", flush=True)

        # A rope maker lives here and works.
        s.put_up((middle[0] + 9, middle[2]))
        x, z = middle[0] + 2, middle[2] + 2

        def ground(dx, dz):
            return x + dx, s.host(f"lay {x + dx},{z + dz} 0 1")[0][0] + 1, z + dz
        assert s.host("bed " + spot(ground(0, 0))) == "BlockEntityBed"
        at = spot(ground(4, 0))
        s.host(f"set chest-east {at} {at}")
        s.host(f"fill {at} flaxtwine:8 knife-generic-copper:1")
        name = s.take_on("ropemaker", middle)
        wait(lambda: busy() and s.host(f"chest {at}").get(FLAX, 0) >= 2, 600, "two coils", 1)
        s.host(f"fill {at} flaxtwine:8")
        wait(lambda: busy().startswith("Making coil"), 300, "them to begin the third one", .3)
        assert flip(FOUNDER, ROPES, False) is None
        seen = mods()
        assert seen[ROPES]["Works"] and not seen[ROPES]["Wanted"] and not seen[ROPES]["Next"], seen
        assert seen[KNOTS]["Works"] and seen[KNOTS]["Wanted"] and not seen[KNOTS]["Next"] and seen[KNOTS]["Needs"] == "Ropes for a trial", seen
        assert json.loads(config.read_text("utf-8"))["Mods"] == {ROPES: False, KNOTS: True, LOOSE: True}
        print(f"PASS after {since()} the ropes are switched off, and so are the knots that need them. Until the next start they work", flush=True)
        s.stop()

        def twine():
            """All of it, also what went into coils and what somebody carries."""
            chest, pack = s.host(f"chest {at}"), s.people()[name]["Pack"] or {}
            return sum(p.get("flaxtwine", 0) + 4 * p.get(FLAX, 0) for p in (chest, pack))
        begin()
        s.do("time set 9", "time set")
        assert s.host("rests") == {"Early": [KNOTS, ROPES], "Note": [KNOTS, ROPES], "World": f"{KNOTS},{ROPES}", "Recipes": 0}, s.host("rests")
        seen = mods()
        assert not seen[ROPES]["Works"] and not seen[KNOTS]["Works"] and seen[LOOSE]["Works"] and seen[ROPES]["Trades"] == ["rope maker"], seen
        trades = s.board(FOUNDER)["Trades"]
        assert "ropemaker" not in trades and "basketmaker" in trades and "matmaker" not in trades, trades
        coils = s.host(f"chest {at}").get(FLAX, 0)
        wait(lambda: busy() and not s.people()[name]["Pack"], 300, "them to put back what they carry", 1)
        until = time.monotonic() + 90
        while time.monotonic() < until:
            assert not busy().startswith("Making"), told[-3:]
            time.sleep(1)
        chest = s.host(f"chest {at}")
        assert chest.get(FLAX, 0) >= max(2, coils) and twine() == 16, (chest, coils, twine())
        print(f"PASS after {since()} both rest: no recipe, nobody with this trade on the board, and {name} lives on. All 16 pieces of twine are there, {chest.get(FLAX, 0)} coils among them", flush=True)

        assert flip(FOUNDER, ROPES, True) is None
        assert not mods()[ROPES]["Works"] and s.seen_mods[ROPES]["Next"] and s.seen_mods[KNOTS]["Next"], s.seen_mods
        s.stop()
        begin()
        s.do("time set 9", "time set")
        assert s.host("rests") == {"Early": [], "Note": [], "World": None, "Recipes": 4} and all(m["Works"] for m in mods().values()), (s.host("rests"), s.seen_mods)
        for _ in range(2):
            s.host(f"take {at} coil-")
        wait(lambda: busy() and s.host(f"chest {at}").get(FLAX, 0) >= 1, 600, "a new coil", 1)
        print(f"PASS after {since()} they are switched on again, and {name} goes on making coils", flush=True)
        s.stop()

        # Taken out, and back again. The knots cannot be there without the ropes.
        away = s.home.with_name(s.home.name + "-away")
        shutil.rmtree(away, ignore_errors=True)
        away.mkdir(parents=True)
        for one in ("ropes", "knots"):
            shutil.move(s.data / "Mods" / one, away / one)
        begin()
        seen = mods()
        assert not seen[ROPES]["Here"] and not seen[ROPES]["Works"] and seen[ROPES]["Wanted"] and "no switch" in flip(FOUNDER, ROPES, False), seen
        s.stop()
        for one in ("ropes", "knots"):
            shutil.move(away / one, s.data / "Mods" / one)
        away.rmdir()
        begin()
        assert all(m["Works"] for m in mods().values()), s.seen_mods
        print(f"PASS after {since()} a mod that is taken out stays on the page as one that is not installed, and is on again when it is back", flush=True)
        s.stop()

        # A mistake in the file. Nobody loses it, and nobody is switched off by it.
        whole = config.read_text("utf-8")
        config.write_text(broken := whole.replace("{", "{ oops ", 1), "utf-8")
        s.start()
        assert s.host("rests")["Note"] == [] and config.read_text("utf-8") == broken
        print(f"PASS after {since()} with a mistake in the settings everything is on, and the file is as it was", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Give the folder that holds SocietySim.Cli.dll.")
    main(Path(sys.argv[1]).resolve())

"""#707: a world that an older version of the mod has saved, under its old ID, goes on under the new one.

    python -B tests/live/oldid.py make <engine folder> <saved world> <new folder>    In a checkout of the older version, with this file in it.
    python -B tests/live/oldid.py open <engine folder> <that folder> [<zip of the older version>]

The older version plays the saved world for a while, with a hiring board, a tame wolf, a child and things of the mod in a chest, and saves it. Then this version
opens it. Everybody has to be there, where they were, with their agreements, and go on with their work. Nothing may be unknown to the game, and nothing in anybody
may still carry the old ID. Then the server starts once more, and nothing is converted twice. With the zip: both versions lie in the Mods folder. Then the older
one goes on alone and the world stays as it is, until its file is taken away.
"""
import json
import math
import shutil
import sqlite3
import sys
import time
from pathlib import Path

from camps import Wild, camps, near
from server import ROOT, wait

ID = json.loads((ROOT / "Villagers/modinfo.json").read_text("utf-8"))["modid"]
OLD = "villagersample"


class World:
    """A saved world and the largest camp in it. Only with what the oldest version of these trials has, too."""

    def __init__(self, engine, saved, port):
        self.s, saved = Wild(engine, ROOT / "run/oldid", port), Path(saved)
        for folder in ("Saves", "ModData"):
            shutil.copytree(saved / folder, self.s.data / folder, dirs_exist_ok=True)
        config = self.s.data / "ModConfig/villagers.json"
        config.parent.mkdir(parents=True, exist_ok=True)
        config.write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
        world = next((saved / "Saves").glob("*.vcdbs"))
        with sqlite3.connect(f"file:{world.as_posix()}?mode=ro", uri=True) as db:
            data = db.execute("select data from gamedata").fetchone()[0].decode("latin1")
        camp = max(json.JSONDecoder().raw_decode(data, data.index('{"Places":['))[0]["Places"], key=lambda c: c["People"] if isinstance(c.get("People"), int) else len(c.get("People") or []))
        self.x, self.y, self.z = (camp["At"][k] for k in "XYZ")
        self.at, self.trunk = (self.x - 512000, self.y, self.z - 512000), "{X},{Y},{Z}".format(**camp["Trunk"])

    def start(self):
        """Nothing of the world is changed."""
        s = self.s
        s.start()
        s.join("Founder", (self.x, self.y + 40, self.z), "admin")
        s.host("mode Founder Spectator")
        s.host(f"load {self.x - 64},{self.z - 64} {self.x + 64},{self.z + 64}", 240)
        s.host("peace")


def seen(w):
    """What has to be the same afterwards."""
    s = w.s
    return dict(
        People=sorted(({k: p[k] for k in ("Name", "Kind", "Village", "Home", "X", "Y", "Z")} | {"Trade": p["Now"]["trade"], "Story": p["Now"]["story"], "Who": s.host("identity " + p["Id"])} for p in near(s, w.at, 90)), key=lambda p: p["Who"]),
        Wolves=[a["Code"] for a in s.host(f"herd {w.x},{w.z} 90") if a["Code"].startswith("tamewolf")],
        Camps=sorted(camps(s)), Chest=s.host("chest " + w.trunk),
        Boards=s.host(f"find {w.x - 40},{w.y - 20},{w.z - 40} {w.x + 40},{w.y + 20},{w.z + 40} hiringboard"))


def odd(s):
    """What the game does not know, or what still has the old ID. The game itself writes on a dead animal what killed it. That goes with the body."""
    found = s.host("strange " + OLD)
    found["Creatures"] = [c for c in found["Creatures"] if any(not entry.startswith("deathByEntity=") for entry in c.split(": ", 1)[1].split("; ") if entry)]
    return found


def make(engine, saved, to):
    w = World(engine, saved, 48222)
    s = w.s
    try:
        w.start()
        wait(lambda: len(near(s, w.at, 90)) >= 3, 60, "the people of the camp")
        s.do("time set 9", "time set")
        (x, z), high = (w.x + 7, w.z + 7), None
        high = next(h for row in s.host(f"lay {x},{z} 3 1") for h in row if h is not None)
        s.host(f"set {ID}:hiringboard-north {x},{high + 1},{z} {x},{high + 1},{z}")
        s.host(f"spawn {ID}:tamewolf-adult-male {w.x + 3},{w.y + 2},{w.z + 3}")
        s.host(f"spawn {ID}:child-small-girl {w.x - 3},{w.y + 2},{w.z + 3}")
        chests = [w.trunk] + [c for c in s.host(f"find {w.x - 40},{w.y - 20},{w.z - 40} {w.x + 40},{w.y + 20},{w.z + 40} chest-") if c != w.trunk]
        for w.trunk in chests:  # The first one with a free place in it.
            try:
                s.host(f"fill {w.trunk} {ID}=hiringboard-north:2")
                break
            except AssertionError:
                assert w.trunk != chests[-1], "Every chest is full."
        time.sleep(60)  # They are at work, and some carry something.
        before = seen(w)
        before["At"] = w.trunk
        before["Warnings"] = sorted({line.split("suspended: ")[1].split(" (")[0] for line in s.text().splitlines() if "Society Sim suspended: " in line})
        assert before["Wolves"] and before["Boards"] and len(before["People"]) >= 4, before
        s.stop()
        to = Path(to)
        for folder in ("Saves", "ModData"):
            shutil.copytree(s.data / folder, to / folder)
        (to / "before.json").write_text(json.dumps(before, indent=1), "utf-8")
        print(f"PASS an older version ({ID}) has saved {len(before['People'])} people: " + ", ".join(p["Name"] for p in before["People"]), flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.stop()


def healthy(s, before):
    """The older version may have had its troubles in this world already. Nothing new may come."""
    known = before["Warnings"]
    new = [line for line in s.text().splitlines() if "Society Sim suspended: " in line and line.split("suspended: ")[1].split(" (")[0] not in known]
    assert not new, new[:5]
    s.healthy("Society Sim suspended: ")


def same(w, before):
    now = seen(w)
    who = lambda all_: {p["Who"]: (p["Name"], p["Kind"], p["Village"], p["Home"], p["Trade"], p["Story"]) for p in all_["People"]}  # noqa: E731
    assert who(now) == who(before), f"Before: {who(before)}\nNow: {who(now)}"
    for a, b in zip(before["People"], now["People"]):
        assert math.dist((a["X"], a["Y"], a["Z"]), (b["X"], b["Y"], b["Z"])) < 60, f"{a['Name']} was at {a} and is at {b}"
    for what in "Wolves", "Camps", "Boards":
        assert now[what] == before[what], f"{what} before: {before[what]}\nNow: {now[what]}"
    assert now["Chest"].get("hiringboard-north") == before["Chest"]["hiringboard-north"], now["Chest"]
    return now


def open_(engine, folder, old=None):
    folder = Path(folder)
    before = json.loads((folder / "before.json").read_text("utf-8"))
    before["Camps"] = [(tuple(at), name) for at, name in before["Camps"]]
    w = World(engine, folder, 48226)
    w.trunk = before.get("At", w.trunk)
    s = w.s
    said, copied = "Kin & Craft was called " + OLD, "files of the simulation of "
    try:
        assert not (s.data / "ModData" / ID).exists()
        if old:
            shutil.copy(old, s.data / "Mods")
            s.start()
            assert "Kin & Craft does not start, because its older version is still here" in s.text(), "It did not notice the older one."
            assert said not in s.text() and not (s.data / "ModData" / ID).exists(), "It has begun with the conversion."
            s.host(f"load {w.x - 64},{w.z - 64} {w.x + 64},{w.z + 64}", 240)
            alone = wait(lambda: near(s, w.at, 90), 60, "the people of the older version")
            assert len(alone) == len(before["People"]), f"Not everybody is there once: {[p['Name'] for p in alone]}"
            s.stop()
            (s.data / "Mods" / Path(old).name).unlink()
            print("PASS with both versions there the older one runs alone, and the world stays as it is", flush=True)
        w.start()
        assert said in s.text() and copied in s.text(), "Nothing was converted."
        print("  " + next(line for line in s.text().splitlines() if said in line).split("Village: ")[1], flush=True)
        wait(lambda: len(near(s, w.at, 90)) >= len(before["People"]), 60, "everybody to be there")
        strange = odd(s)
        assert not any(strange.values()), f"Something still has the old ID, or the game does not know it: {strange}"
        same(w, before)
        print(f"PASS all {len(before['People'])} people, the wolf, the board, the chest and the agreements are as they were", flush=True)
        for line in s.text().splitlines():
            assert "was lost and is back" not in line and "cannot be brought back" not in line, line
        # They go on with what they do.
        first, busy, began = {p["Name"]: p["Now"]["activity"] for p in near(s, w.at, 90)}, set(), time.monotonic()
        while time.monotonic() - began < 150 and len(busy) < min(4, len(before["People"]) - 1):
            for p in near(s, w.at, 90):
                if p["Now"]["activity"] != first.get(p["Name"]) and p["Now"]["job"] not in ("", None):
                    busy.add(p["Name"])
            time.sleep(2)
        assert len(busy) >= min(3, len(before["People"]) - 2), f"Only {busy} do something. {[(p['Name'], p['Now']) for p in near(s, w.at, 90)]}"
        healthy(s, before)
        print(f"PASS {', '.join(sorted(busy))} go on with their work", flush=True)
        now = seen(w)
        s.stop()
        assert (s.data / "ModData" / OLD).exists(), "The old files of the simulation are gone."
        w.start()
        assert said not in s.text() and copied not in s.text(), "It converted the world once more."
        wait(lambda: len(near(s, w.at, 90)) >= len(before["People"]), 60, "everybody to be there again")
        assert not any(odd(s).values()), odd(s)
        same(w, now)
        healthy(s, before)
        print("PASS after another start everything is still there, and nothing was converted again", flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.stop()


if __name__ == "__main__":
    {"make": make, "open": open_}[sys.argv[1]](Path(sys.argv[2]).resolve(), *sys.argv[3:])

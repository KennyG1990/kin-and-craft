"""Live trial: a villager makes an empty room their workplace, and works there.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/furnish.py run/local-01/engine smith

There is an empty room, and a chest outside with the furniture, the tools and the materials for one trade. Nobody
tells the villager anything but the trade. They walk in, look around, decide what goes where, set it up, fetch the
rest and work. The game is closed and opened again while they set things up. Trades: smith, cook, baker, glass.

The smith does more: at first there is a table in the room, so it is not empty. In the end the player clears the
room, and the smith sets it up once more, although they carry their tools.
"""
from collections import Counter
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from timber import hire, resident
from trades import TRADES

WEST, EAST, NORTH, SOUTH = 512040, 512047, 512024, 512030  # The walls, as in Site.cs.
YARD, DOOR = (512060, 3, 512026), (512043, 3, 512030)
MIDDLE = ((WEST + EAST + 1) / 2, 3, (NORTH + SOUTH + 1) / 2)
SMITH = ("villagersample:resident-bera", "smith", "Smithing")
ROOMS = {"smith": "smithy", "cook": "kitchen", "baker": "bakery", "glass": "glassworks"}
FURNITURE = {"smith": {"chest": 3, "anvil": 1, "forge": 1, "ingotmold": 1, "firepit": 1}, "cook": {"chest": 2, "firepit": 1},
             "baker": {"chest": 2, "clayoven": 1}, "glass": {"chest": 2, "bloomerybase": 1, "bloomerychimney": 1}}
TOOLS = Counter({"firestarter": 1, "tongs": 1, "crucible-blue-fired": 1})  # What a smith carries from one order to the next.
MADE = {"smith": "hammer-copper", "cook": "bowl-blue", "baker": "bread-spelt", "glass": "glass-plain"}


def block(s, x, y, z):
    return s.api(f"block?x={x}&y={y}&z={z}")["server"]


def inside(s):
    """Everything that stands in the room: where, and what."""
    return {(x, y, z): code for x in range(WEST + 1, EAST) for z in range(NORTH + 1, SOUTH) for y in (3, 4)
            if (code := block(s, x, y, z)["block"].removeprefix("game:")) != "air"}


def goods(s, at):
    found = Counter()
    for slot in block(s, *at)["inventory"]["slots"]:
        if slot["count"]:
            found[slot["code"].removeprefix("game:")] += slot["count"]
    return found


def rest(given, room):
    """What is left in the chest when all of this stands in the room. The firewood goes back."""
    used = Counter({"firepit-cold": "drygrass"}.get(what, what) for what in room.values())
    kinds = {"chest": "chest-east", "clayoven": "clayoven-north", "bloomerybase": "bloomerybase-north"}
    return given - Counter({kinds.get(what.split("-")[0], what): n for what, n in used.items() if not what.startswith("chest")}) - \
        Counter({"chest-east": sum(n for what, n in used.items() if what.startswith("chest"))})


def above(s, name):
    s.aim((MIDDLE[0], 3, MIDDLE[2]), (MIDDLE[0], 12, MIDDLE[2] + 1.5))
    clear(s, name)


def clear(s, name):
    """A picture without the chat and the map over it."""
    s.api("command", dict(text=".testhud", wait_ms=250))
    time.sleep(1)
    s.photo(name)
    s.api("command", dict(text=".testhud", wait_ms=250))


def drawn(room):
    for z in range(NORTH, SOUTH + 1):
        print("   ", "".join("D" if (x, 3, z) == DOOR else "#" if x in (WEST, EAST) or z in (NORTH, SOUTH) else
                             room.get((x, 3, z), ".")[0].upper() if (x, 3, z) in room else "." for x in range(WEST, EAST + 1)), flush=True)


def main(simulation, trade):
    code, duty, label = SMITH if trade == "smith" else (TRADES[trade][0], TRADES[trade][1].split()[0], TRADES[trade][2])
    report = dict(trade=trade)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "room:" + trade, code, duty + " stay", label)
        assert not inside(s)
        given = goods(s, YARD)
        seen, stuck = [], []

        def follow(done, seconds, what, patience=60):
            def ready():
                now = resident(s, code)[1]
                step = [now.get(k) for k in ("activity", "job", "result")]
                if not seen or seen[-1] != step:
                    seen.append(step)
                    print("  They:", step, flush=True)
                stuck[:] = (stuck or [time.monotonic()]) if step[1] == "blocked" else []
                assert not stuck or time.monotonic() - stuck[0] < patience, (step, now.get("builderProblem"))
                return done(now)
            return wait(ready, seconds, what)

        if trade == "smith":
            follow(lambda now: "Going" in now.get("activity", ""), 120, "them to go to the room")
            s.command("testsite table", "Site ready.")
            follow(lambda now: "no empty room any more" in now.get("activity", ""), 90, "them to see the table")
            print("PASS they saw that somebody had put a table into the room", flush=True)
            follow(lambda now: "there is no empty room" in now.get("activity", ""), 90, "them to look for another room")
            s.command("testsite notable", "Site ready.")
            print("PASS a room with a table in it is not empty", flush=True)
        began = time.monotonic()
        follow(lambda now: "Thinking about" in now.get("activity", ""), 120, "them to look at the room")
        above(s, "looking")
        print(f"PASS they went to look at the room by themselves, after {time.monotonic() - began:.0f} seconds", flush=True)
        total = sum(FURNITURE[trade].values())
        follow(lambda now: len(inside(s)) >= (2 if total > 4 else 1), 180, "the first things in the room")
        s.stop()
        s.play()
        put = len(inside(s))
        if put < total:
            print(f"PASS {put} of {total} things stood in the room when the game was closed", flush=True)
        assert put < total or total < 5, put  # Three things are quickly down.
        follow(lambda now: len(inside(s)) >= total, 240, "the whole room")
        follow(lambda now: "Set up my" in now.get("activity", ""), 60, "them to bring back the rest")
        assert goods(s, YARD) == rest(given, inside(s)), (goods(s, YARD), rest(given, inside(s)))
        print("PASS everything that they did not need is back in the chest", flush=True)
        follow(lambda now: re.search(r"\(\w+\): .* at ", s.command("villagepact workplace", "")), 120, "them to have a workplace")
        report["furnished"] = round(time.monotonic() - began)
        room = inside(s)
        drawn(room)
        kinds = Counter(re.split("-", code)[0] for code in room.values())
        assert kinds == Counter(FURNITURE[trade]), (kinds, room)
        places = s.command("villagepact workplace", "")
        spots = {name: (512000 + int(x), int(y), 512000 + int(z)) for name, x, y, z in re.findall(r"([a-z][a-z ]*) at (-?\d+), (-?\d+), (-?\d+)", places)}
        assert len(set(spots.values())) == len(spots) > FURNITURE[trade]["chest"] and all(at in room for at in spots.values()), (places, room)
        print(f"PASS everything stands in the room, and it is their workplace: {places}", flush=True)
        for at in [at for at, what in room.items() if what.startswith("chest")]:
            angle = int(s.command("testsite angle:" + ",".join(map(str, at)), "Angle").split()[1]) % 360
            step = {0: (0, 1), 90: (1, 0), 180: (0, -1), 270: (-1, 0)}[angle]
            front = (at[0] + step[0], 3, at[2] + step[1])
            assert front not in room and WEST < front[0] < EAST and NORTH < front[2] < SOUTH, ("A chest opens to something", at, angle, room)
        print("PASS every chest opens into the room", flush=True)
        above(s, "furnished")
        s.aim(MIDDLE, (DOOR[0] + .5, 3.2, SOUTH - .7))
        clear(s, "inside")

        s.command("time calendarspeedmul 1", "")
        s.aim(MIDDLE, (DOOR[0] + .5, 3, SOUTH + 4))
        store = spots["store chest"]
        follow(lambda now: any(what.startswith(MADE[trade]) for what in goods(s, store)), 900, "them to make something there", 120)
        report.update(worked=round(time.monotonic() - began), room={",".join(map(str, at)): what for at, what in room.items()}, given=given,
                      left=goods(s, YARD), store=goods(s, store), steps=[step[0] for step in seen])
        # A bloomery has to be broken open for its glass.
        spent = {at for at, what in room.items() if trade == "glass" and what.startswith("bloomery")}
        assert inside(s).keys() == room.keys() - spent, inside(s)
        above(s, "working")
        print(f"PASS they made {dict(goods(s, store))} in the {ROOMS[trade]} that they set up", flush=True)

        if trade == "smith":  # They take a break of an hour first, which is a minute here.
            s.command("villagepact keep 0", "The village keeps")
            follow(lambda now: now.get("job") == "done", 120, "them to put everything away")
            s.command("testsite again:smith", "Site ready.")
            s.command(f"villagepact workplace free {who[1]}", "is free")
            assert not inside(s)
            seen.clear()
            follow(lambda now: "Set up my" in now.get("activity", ""), 300, "them to set it up again")
            assert Counter(re.split("-", code)[0] for code in inside(s).values()) == Counter(FURNITURE[trade]), inside(s)
            assert goods(s, YARD) == rest(given, inside(s)) + TOOLS, (goods(s, YARD), rest(given, inside(s)) + TOOLS)
            print("PASS they set it up once more, and put their own tools into the chest for that", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, **report), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[2] not in ROOMS:
        raise SystemExit(f"Give the folder that holds SocietySim.Cli.exe, and a trade: {', '.join(ROOMS)}.")
    try:
        main(Path(sys.argv[1]), sys.argv[2])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

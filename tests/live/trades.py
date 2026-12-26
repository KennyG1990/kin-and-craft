"""Live trial: a villager gets one order and nothing else, and finds the workplace and the supplies alone.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/trades.py run/local-01/engine cook

The trades are arborist, cook, baker, potter and glass. Nothing is selected. The supplies lie in other slots
than the villagers were taught at first, and the nearest chest holds other things, so it is not the store.
The supplies are enough for one order. The next one must be refused with what is missing.
The workplace must be the same before and after. The potter and the glassmaker then lose theirs and get it back.
"""
import json
from pathlib import Path
import sys

from editor import ROOT, Refused, Session, wait
from timber import PERSON as IVO, STORE, TOOLS, beside, hire, picture, receipts, resident

SUPPLY, OTHER, SHELF = (512077, 3, 512012), (512075, 3, 512011), (512071, 3, 512011)
# Who, agreement, word for the order, answer, products, what is missing afterwards, and minutes.
TRADES = {
    "arborist": (IVO, "arborist", "Forestry", "timber", "Timber harvest ordered.", {"log-placed-pine-ud": 4}, "grown tree", 4),
    "cook": ("villagersample:resident-pia", "cook", "Cooking", "cook", "Cooking ordered.",
             {"bowl-blue-meal": 1, "claypot-blue-cooked": 1}, "firepit at", 6),
    "baker": ("villagersample:resident-otto", "baker", "Baking", "baker", "Baking ordered.",
              {"bread-spelt-perfect": 1}, "clay oven at", 8),
    "potter": ("villagersample:resident-tala", "potter day", "Pottery", "potter", "Pottery ordered.",
               {"bowl-blue-fired": 1}, "still needs", 20),
    "glass": ("villagersample:resident-enno", "glass day", "Glassmaking", "glass", "Glassmaking ordered.",
              {"glass-plain": 2}, "still needs 4 quartz", 20),
}


def chest(s, at):
    """What lies in which slot of a chest."""
    slots = s.api("block?x={}&y={}&z={}".format(*at))["server"]["inventory"]["slots"]
    return {n: (slot["code"].removeprefix("game:"), slot["count"]) for n, slot in enumerate(slots) if slot["count"]}


def regain(s, trade, person, label, station=(512074, 512014)):
    """The villager loses the workplace and gets it back. A pit is chosen by its floor. The bloomery is broken
    now, and only the ground below it is left."""
    x, z = station
    rows = lambda: [row for row in s.command("villagepact workplace", "").split("\n") if f"({label.lower()})" in row]
    home, = rows()
    s.command(f"villagepact workplace free {person}", "is free")
    assert not rows(), rows()
    if trade == "potter":
        s.choose((x, 1.6, z - .2), (x + .5, 3, z + 1.7), "villagepact kiln", "Selected kiln")  # Somebody may push the player aside.
    else:
        s.aim((x + .5, 3, z + .5), (x + .5, 3, z + 2.5))
    s.command(f"villagepact workplace {person}", "from now on.")
    again, = rows()
    assert home.startswith(again), (home, again)  # The empty chest is not known yet.
    print(f"PASS {trade} lost the workplace and got it back", flush=True)


def main(simulation, trade):
    code, agreement, label, word, said, products, missing, minutes = TRADES[trade]
    duty = agreement.split()[0]
    supply, store = (TOOLS, STORE) if trade == "arborist" else (SUPPLY, SHELF)
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        hire(s, "build" if trade == "arborist" else trade, code, agreement, label, 8 if "day" in agreement else 10)
        roster = lambda: s.command("villagepact workplace", "")
        wait(lambda: f"({label.lower()})" in roster().lower(), 20, "the villager to get a workplace")
        home = roster()
        before = chest(s, supply)
        other = None if trade == "arborist" else chest(s, OTHER)
        beside(s, code)
        person, _ = resident(s, code)
        s.command("time calendarspeedmul 1", "")
        s.command(f"villagepact {word} {person}", said)
        seen, fast = [], False

        def finished():
            nonlocal fast
            now = resident(s, code)[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not seen or seen[-1] != step:
                if not seen or seen[-1][0].split("\u00b7")[0] != step[0].split("\u00b7")[0]:
                    print(f"  {trade}:", step, flush=True)
                seen.append(step)
            # A kiln and a bloomery burn for most of a day, and a night is long too.
            burning = "h left" in step[0] or step[0] == "Sleeping"
            if trade in ("potter", "glass") and burning != fast:
                fast = burning
                s.command(f"time calendarspeedmul {8 if fast else 1}", "")
            assert step[1] != "blocked", (step, now.get(duty + "Problem"))
            return step[1:] == ["done", "deposit completed"] and not now.get("unsettled")
        wait(finished, minutes * 60, "the order to be finished")
        picture(s, code, trade)
        made, after = {}, chest(s, supply)
        for name, count in chest(s, store).values():
            made[name] = made.get(name, 0) + count
        assert all(made.get(name) == count for name, count in products.items()), made
        assert other is None or chest(s, OTHER) == other, chest(s, OTHER)
        # Everything that is left lies where it was, and nothing was taken that the trade does not need.
        assert all(before.get(slot, (None,))[0] == name for slot, (name, _) in after.items() if name != "burnedbrick-fire"), (before, after)
        # Firing takes a day. When the night comes they put it off, sleep, and go on with it (#502).
        did = [(verb, result) for _, verb, result in receipts(s) if result != "interrupted"]
        assert all(result == "completed" or (verb, result) == ("fire", "declined") and ("rest", "completed") in did[n:] and ("fire", "completed") in did[n:]
                   for n, (verb, result) in enumerate(did)), did
        print(f"PASS {trade} found everything alone and delivered {products}", flush=True)

        assert roster() == home, (roster(), home)
        beside(s, code, 3, -2)  # Not where a new bloomery has to stand.
        answer = s.command(f"villagepact {word} {person} {resident(s, code)[1][duty + 'Order']}", missing, refused=True)
        print("PASS the next order was refused:", str(answer)[:300], flush=True)

        if trade in ("potter", "glass"):
            regain(s, trade, person, label)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, trade=trade, seen=seen), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[2] not in TRADES:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, and one of " + ", ".join(TRADES) + ".")
    try:
        main(Path(sys.argv[1]), sys.argv[2])
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")

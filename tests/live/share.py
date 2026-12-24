"""Live trial: a village feeds its own fires.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/share.py run/local-01/engine

A wood cutter, a baker, a potter and a glassmaker live here. The baker and the potter have no firewood, and the potter
has no sticks. Nobody puts anything in a chest. The wood cutter must fell a tree, split the logs and store the firewood.
The others must fetch it, and bake and burn with it. The player asks for one bread, which has to wait for the firewood.
The glassmaker has quartz for one order. They must fetch more, and then build a new bloomery where they broke the last one.
The game is closed once while somebody carries goods. Every log, stick and piece of firewood is counted at the end.
"""
import json
from pathlib import Path
import sys
import time

from editor import ROOT, Refused, Session, wait
from recovery import reopen
from timber import STORE, TOOLS, arrive, beside, join, resident
from trades import TRADES, chest

CROWD = ["arborist", "baker", "potter", "glass"]
SUPPLY = dict(baker=(512059, 3, 512020), potter=(512069, 3, 512006))
SHELF = dict(baker=(512053, 3, 512019), potter=(512063, 3, 512005), glass=(512053, 3, 512027))


def total(s, at):
    found = {}
    for name, count in chest(s, at).values():
        found[name] = found.get(name, 0) + count
    return found


def main(simulation):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512066.5, 3, 512021), (512066.5, 3, 512018.5))
        s.command("testsite share", "Site ready.")
        crowd = {}
        for n, trade in enumerate(CROWD):
            code, agreement, label = TRADES[trade][:3]
            bed = (512060 + 2 * n, 3, 512021)
            who = arrive(s, code, bed[0] + .5, 512016.5)
            if not n:
                s.command("villagepact found Trial", "Founded Trial.")
                s.command("villagepact newcomer off", "Nobody new comes to Trial.")  # Everybody here is part of the trial.
                s.command("villagepact keep 0", "The village keeps: arborist 0, baker 0")
            crowd[trade] = join(s, who, agreement.split()[0] + " stay", label, bed, (bed[0] + .5, 3, 512018.5))
        # Bread only when the player asks, and glass for two orders.
        s.command("villagepact keep 1", "The village keeps: arborist 1, baker 1")
        s.command("villagepact keep glass 3", "glass 3")
        s.command("villagepact keep baker 0", "baker 0")
        beside(s, crowd["baker"])
        s.command(f"villagepact baker {crowd['baker'][1]}", " waits for firewood from ")
        s.command(f"villagepact baker {crowd['baker'][1]}", "still waits for firewood from ")
        print("PASS the baker says who they wait for, and asking twice is one order", flush=True)
        steps = {trade: [] for trade in CROWD}
        s.command("time calendarspeedmul 1", "")
        fast = False

        def look():
            """What everybody does, and what they say they did."""
            nonlocal fast
            now, working = {}, False
            for trade, who in crowd.items():
                seen = resident(s, who)[1]
                now[trade] = seen.get("activity", "")
                if not steps[trade] or steps[trade][-1] != now[trade]:
                    steps[trade].append(now[trade])
                    print(f"  {trade}: {now[trade]}", flush=True)
                working |= seen.get("job") not in ("done", "", None) and "h left" not in now[trade] and now[trade] != "Sleeping"
            if fast == working:
                fast = not working
                s.command(f"time calendarspeedmul {8 if fast else 1}", "")
            return now

        def said(trade, words):
            look()
            return any(words in step for step in steps[trade])
        try:
            wait(lambda: said("arborist", "Splitting logs"), 400, "the wood cutter to split logs")
            # Before they had chosen this store, quartz in it would look like the supplies of a glassmaker.
            s.command("testsite quartz", "Site ready.")
            wait(lambda: any(step.startswith("Bringing") for step in look().values()), 300, "somebody to carry something")
            reopen(s)
            s.command("time calendarspeedmul 1", "")
            fast = False
            print("PASS the game was closed while somebody carried goods", flush=True)
            wait(lambda: look() and total(s, SHELF["baker"]).get("bread-spelt-perfect", 0) >= 1, 900, "bread")
            print("PASS the baker has firewood and bakes", flush=True)
            wait(lambda: look() and total(s, SHELF["potter"]).get("bowl-blue-fired", 0) >= 1, 1500, "a fired bowl")
            print("PASS the potter has sticks and firewood, and burns a bowl", flush=True)
            wait(lambda: look() and total(s, SHELF["glass"]).get("glass-plain", 0) >= 4, 1500, "glass from a second bloomery")
            print("PASS the glassmaker fetched quartz and built a new bloomery", flush=True)
            # Nobody is in the middle of something.
            wait(lambda: look() and all(resident(s, who)[1].get("job") == "done" for who in crowd.values()), 600, "everybody to finish")
        finally:
            s.photo("share")
            for trade in CROWD:
                print(f"  {trade}:", " > ".join(steps[trade])[-1500:], flush=True)

        store, baker, potter = total(s, STORE), total(s, SUPPLY["baker"]), total(s, SUPPLY["potter"])
        felled = 4 * int(resident(s, crowd["arborist"])[1]["orders"])
        split = felled - store.get("log-placed-pine-ud", 0)
        baked = total(s, SHELF["baker"])["bread-spelt-perfect"]
        burnt = total(s, SHELF["potter"])["bowl-blue-fired"]
        wood = store.get("firewood", 0) + baker.get("firewood", 0) + potter.get("firewood", 0)
        assert baked == 1, baked
        assert split > 0 and wood + 4 * baked + 4 * burnt == 4 * split, (store, baker, potter, felled, baked, burnt)
        print(f"PASS {felled} logs were felled and {split} split. All {4 * split} pieces of firewood are accounted for", flush=True)
        sticks = store.get("stick", 0) + potter.get("stick", 0) + 8 * burnt
        assert sticks >= 20 and potter.get("stick", 0) > 0, (sticks, store, potter)
        assert set(total(s, TOOLS)) == {"axe-felling-copper"}, total(s, TOOLS)
        print("PASS the sticks went to the potter, and the axe is back in its chest", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, steps=steps, store=store, baker=baker, potter=potter,
        minutes=round((time.monotonic() - began) / 60, 1)), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
